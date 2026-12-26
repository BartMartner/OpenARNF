using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Stands in for GrabPass. Draws the 2D renderer's sprites itself, a run of sorting layers at a time: up to and
/// including each distort layer, then a copy of the target into _GrabTexture, then that layer's MegaBeastDistort
/// passes. The 2D renderer's own layer mask must be Nothing, or everything is drawn twice.
/// </summary>
public class DistortGrabFeature : ScriptableRendererFeature
{
    [SerializeField] private string[] _distortLayers = { "Background1", "Default", "AboveTiles", "AboveFadeAways", "Foreground1" };
    [SerializeField] private LayerMask _layerMask = ~0;
    [Tooltip("A camera that sees only these layers draws without grabs or distort passes.")]
    [SerializeField] private LayerMask _ungrabbedLayers;

    private DistortGrabPass _pass;

    public override void Create() => _pass = new DistortGrabPass();

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        _pass.Setup(_distortLayers, _layerMask, _ungrabbedLayers);
        renderer.EnqueuePass(_pass);
    }

    private class DistortGrabPass : ScriptableRenderPass2D
    {
        private static readonly List<ShaderTagId> _spriteTags = new() { new("SRPDefaultUnlit"), new("Universal2D") };
        private static readonly List<ShaderTagId> _distortTags = new() { new("MegaBeastDistort") };
        private static readonly int _grabTexture = Shader.PropertyToID("_GrabTexture");
        private static readonly int _grabTexelSize = Shader.PropertyToID("_GrabTexture_TexelSize");
        private static readonly int _rendererColor = Shader.PropertyToID("_RendererColor");

        private readonly List<short> _layerValues = new();
        private LayerMask _layerMask;
        private LayerMask _ungrabbedLayers;

        private class DrawData
        {
            public RendererListHandle list;
            public TextureHandle grab;
            public bool hasGrab;
        }

        public DistortGrabPass()
        {
            renderPassEvent2D = RenderPassEvent2D.AfterRenderingSprites;
            //the back buffer cannot be copied from
            requiresIntermediateTexture = true;
        }

        public void Setup(string[] distortLayers, LayerMask layerMask, LayerMask ungrabbedLayers)
        {
            _layerMask = layerMask;
            _ungrabbedLayers = ungrabbedLayers;
            renderPassSortingLayerID = SortingLayer.layers[0].id;
            _layerValues.Clear();
            foreach (var name in distortLayers)
            {
                var id = SortingLayer.NameToID(name);
                if (SortingLayer.IsValid(id)) { _layerValues.Add((short)SortingLayer.GetLayerValueFromID(id)); }
            }
            _layerValues.Sort();
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var color = resources.activeColorTexture;

            if ((frameData.Get<UniversalCameraData>().camera.cullingMask & ~_ungrabbedLayers) == 0)
            {
                Draw(graph, frameData, "Sprites", _spriteTags, short.MinValue, short.MaxValue, TextureHandle.nullHandle);
                return;
            }

            var desc = graph.GetTextureDesc(color);
            desc.name = "_GrabTexture";
            desc.clearBuffer = false;
            desc.msaaSamples = MSAASamples.None;
            var grab = graph.CreateTexture(desc);

            var low = short.MinValue;
            foreach (var value in _layerValues)
            {
                Draw(graph, frameData, "Sprites", _spriteTags, low, value, TextureHandle.nullHandle);
                graph.AddCopyPass(color, grab, "Grab");
                Draw(graph, frameData, "Distort", _distortTags, value, value, grab);
                low = (short)(value + 1);
            }
            Draw(graph, frameData, "Sprites", _spriteTags, low, short.MaxValue, TextureHandle.nullHandle);
        }

        private void Draw(RenderGraph graph, ContextContainer frameData, string name, List<ShaderTagId> tags,
                          short low, short high, TextureHandle grab)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var rendering = frameData.Get<UniversalRenderingData>();
            var camera = frameData.Get<UniversalCameraData>();
            var lights = frameData.Get<UniversalLightData>();

            using var builder = graph.AddRasterRenderPass<DrawData>(name, out var data);

            var drawing = RenderingUtils.CreateDrawingSettings(tags, rendering, camera, lights, SortingCriteria.CommonTransparent);
            var sorting = drawing.sortingSettings;
            sorting.distanceMetric = camera.camera.orthographic ? DistanceMetric.Orthographic : DistanceMetric.Perspective;
            drawing.sortingSettings = sorting;

            var filtering = new FilteringSettings(RenderQueueRange.all, _layerMask)
            {
                sortingLayerRange = new SortingLayerRange(low, high)
            };

            data.list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));
            builder.UseRendererList(data.list);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            if (resources.activeDepthTexture.IsValid()) { builder.SetRenderAttachmentDepth(resources.activeDepthTexture); }

            data.hasGrab = grab.IsValid();
            data.grab = grab;
            if (data.hasGrab) { builder.UseTexture(grab); }

            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (DrawData d, RasterGraphContext context) =>
            {
                context.cmd.SetGlobalColor(_rendererColor, Color.white);
                if (d.hasGrab)
                {
                    RTHandle grab = d.grab;
                    var size = new Vector2(grab.rt.width, grab.rt.height);
                    context.cmd.SetGlobalTexture(_grabTexture, d.grab);
                    context.cmd.SetGlobalVector(_grabTexelSize, new Vector4(1 / size.x, 1 / size.y, size.x, size.y));
                }
                context.cmd.DrawRendererList(d.list);
            });
        }
    }
}
