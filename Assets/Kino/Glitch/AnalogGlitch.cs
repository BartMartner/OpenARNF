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
    [AddComponentMenu("Kino Image Effects/Analog Glitch")]
    public class AnalogGlitch : MonoBehaviour
    {
        private static readonly int _scanLineJitterId = Shader.PropertyToID("_ScanLineJitter");
        private static readonly int _verticalJumpId = Shader.PropertyToID("_VerticalJump");
        private static readonly int _horizontalShakeId = Shader.PropertyToID("_HorizontalShake");
        private static readonly int _colorDriftId = Shader.PropertyToID("_ColorDrift");

        [SerializeField, Range(0, 1)] float _scanLineJitter = 0;
        [SerializeField, Range(0, 1)] float _verticalJump = 0;
        [SerializeField, Range(0, 1)] float _horizontalShake = 0;
        [SerializeField, Range(0, 1)] float _colorDrift = 0;

        [Tooltip("The renderer showing this camera's texture. Empty uses the MainCamera's screen.")]
        [SerializeField] Renderer _screen;

        float _verticalJumpTime;
        GlitchScreen _glitchScreen;

        public float scanLineJitter { get => _scanLineJitter; set => _scanLineJitter = value; }
        public float verticalJump { get => _verticalJump; set => _verticalJump = value; }
        public float horizontalShake { get => _horizontalShake; set => _horizontalShake = value; }
        public float colorDrift { get => _colorDrift; set => _colorDrift = value; }

        void Awake() => _glitchScreen = new GlitchScreen(this, _screen);

        void LateUpdate()
        {
            _verticalJumpTime += Time.deltaTime * _verticalJump * 11.3f;

            var sl_thresh = Mathf.Clamp01(1.0f - _scanLineJitter * 1.2f);
            var sl_disp = 0.002f + Mathf.Pow(_scanLineJitter, 3) * 0.05f;

            _glitchScreen.Set(block =>
            {
                block.SetVector(_scanLineJitterId, new Vector2(sl_disp, sl_thresh));
                block.SetVector(_verticalJumpId, new Vector2(_verticalJump, _verticalJumpTime));
                block.SetFloat(_horizontalShakeId, _horizontalShake * 0.2f);
                block.SetVector(_colorDriftId, new Vector2(_colorDrift * 0.04f, Time.time * 606.11f));
            });
        }

        void OnDisable()
        {
            _glitchScreen?.Set(block =>
            {
                block.SetVector(_scanLineJitterId, Vector4.zero);
                block.SetVector(_verticalJumpId, Vector4.zero);
                block.SetFloat(_horizontalShakeId, 0);
                block.SetVector(_colorDriftId, Vector4.zero);
            });
        }
    }
}
