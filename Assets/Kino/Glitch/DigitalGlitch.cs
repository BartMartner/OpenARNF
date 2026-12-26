//
// KinoGlitch - Video glitch effect
//
// Copyright (C) 2015 Keijiro Takahashi
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of
// this software and associated documentation files (the "Software"), to deal in
// the Software without restriction, including without limitation the rights to
// use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
// the Software, and to permit persons to whom the Software is furnished to do so,
// subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
// FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
// IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
// CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
using UnityEngine;

namespace Kino
{
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Kino Image Effects/Digital Glitch")]
    public class DigitalGlitch : MonoBehaviour
    {
        private static readonly int _intensityId = Shader.PropertyToID("_Intensity");
        private static readonly int _noiseTexId = Shader.PropertyToID("_NoiseTex");
        private static readonly int _trashTexId = Shader.PropertyToID("_TrashTex");

        [SerializeField, Range(0, 1)] float _intensity = 0;

        [Tooltip("The renderer showing this camera's texture. Empty uses the MainCamera's screen.")]
        [SerializeField] Renderer _screen;

        Camera _camera;
        GlitchScreen _glitchScreen;
        Texture2D _noiseTexture;
        RenderTexture _trashFrame1;
        RenderTexture _trashFrame2;

        public float intensity { get => _intensity; set => _intensity = value; }

        static Color RandomColor() => new(Random.value, Random.value, Random.value, Random.value);

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _glitchScreen = new GlitchScreen(this, _screen);
        }

        void SetUpNoise()
        {
            if (_noiseTexture) return;

            _noiseTexture = new Texture2D(64, 32, TextureFormat.ARGB32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
            };
            UpdateNoiseTexture();
        }

        void UpdateNoiseTexture()
        {
            var color = RandomColor();

            for (var y = 0; y < _noiseTexture.height; y++)
            {
                for (var x = 0; x < _noiseTexture.width; x++)
                {
                    if (Random.value > 0.89f) color = RandomColor();
                    _noiseTexture.SetPixel(x, y, color);
                }
            }

            _noiseTexture.Apply();
        }

        static RenderTexture MatchTrashFrame(RenderTexture frame, Texture source)
        {
            if (frame && frame.width == source.width && frame.height == source.height) return frame;
            if (frame) { Destroy(frame); }
            return new RenderTexture(source.width, source.height, 0) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point };
        }

        void LateUpdate()
        {
            SetUpNoise();
            if (Random.value > Mathf.Lerp(0.9f, 0.5f, _intensity)) { UpdateNoiseTexture(); }

            var source = _camera.targetTexture;
            if (!source) return;

            _trashFrame1 = MatchTrashFrame(_trashFrame1, source);
            _trashFrame2 = MatchTrashFrame(_trashFrame2, source);

            var fcount = Time.frameCount;
            if (fcount % 13 == 0) Graphics.Blit(source, _trashFrame1);
            if (fcount % 73 == 0) Graphics.Blit(source, _trashFrame2);

            var trashFrame = Random.value > 0.5f ? _trashFrame1 : _trashFrame2;
            _glitchScreen.Set(block =>
            {
                block.SetFloat(_intensityId, _intensity);
                block.SetTexture(_noiseTexId, _noiseTexture);
                block.SetTexture(_trashTexId, trashFrame);
            });
        }

        void OnDisable() => _glitchScreen?.Set(block => block.SetFloat(_intensityId, 0));

        void OnDestroy()
        {
            Destroy(_noiseTexture);
            Destroy(_trashFrame1);
            Destroy(_trashFrame2);
        }
    }
}
