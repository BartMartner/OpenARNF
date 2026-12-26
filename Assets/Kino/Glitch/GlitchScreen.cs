using System;
using UnityEngine;

namespace Kino
{
    /// <summary>
    /// The screen renderer a glitch writes to: its own, or else whichever renderer its MainCamera currently shows.
    /// The glitches share the renderer's property block, so each reads it back before writing its own properties.
    /// </summary>
    public class GlitchScreen
    {
        private readonly Renderer _screen;
        private readonly MainCamera _camera;
        private readonly MaterialPropertyBlock _block = new();

        public GlitchScreen(Component owner, Renderer screen)
        {
            _screen = screen;
            _camera = owner.GetComponent<MainCamera>();
        }

        public void Set(Action<MaterialPropertyBlock> write)
        {
            var renderer = _screen ? _screen : _camera ? _camera.screenMesh : null;
            if (!renderer) return;

            renderer.GetPropertyBlock(_block);
            write(_block);
            renderer.SetPropertyBlock(_block);
        }
    }
}
