// Draws a view's texture to the display through the Kino glitches, digital then analog, each sample snapped to a
// texel of the view's texture. With the glitch properties at their defaults it draws the texture unchanged.
Shader "MegaBeast/Screen"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _NoiseTex ("Glitch Noise", 2D) = "black" {}
        _TrashTex ("Glitch Trash Frame", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            sampler2D _NoiseTex;
            sampler2D _TrashTex;

            float _Intensity;
            float2 _ScanLineJitter; // (displacement, threshold)
            float2 _VerticalJump;   // (amount, time)
            float _HorizontalShake;
            float2 _ColorDrift;     // (amount, time)

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            float2 Snap(float2 uv)
            {
                return (floor(uv * _MainTex_TexelSize.zw) + 0.5) * _MainTex_TexelSize.xy;
            }

            float nrand(float x, float y)
            {
                return frac(sin(dot(float2(x, y), float2(12.9898, 78.233))) * 43758.5453);
            }

            float3 Digital(float2 uv)
            {
                uv = Snap(uv);
                float4 glitch = tex2D(_NoiseTex, uv);

                float thresh = 1.001 - _Intensity * 1.001;
                float w_d = step(thresh, pow(glitch.z, 2.5));
                float w_f = step(thresh, pow(glitch.w, 2.5));
                float w_c = step(thresh, pow(glitch.z, 3.5));

                float2 displaced = frac(uv + glitch.xy * w_d);
                float3 color = lerp(tex2D(_MainTex, displaced).rgb, tex2D(_TrashTex, displaced).rgb, w_f);

                float3 neg = saturate(color.grb + (1 - dot(color, 1)) * 0.5);
                return lerp(color, neg, w_c);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = Snap(i.uv);
                float u = uv.x;
                float v = uv.y;

                float jitter = nrand(v, _Time.x) * 2 - 1;
                jitter *= step(_ScanLineJitter.y, abs(jitter)) * _ScanLineJitter.x;

                float jump = lerp(v, frac(v + _VerticalJump.y), _VerticalJump.x);
                float shake = (nrand(_Time.x, 2) - 0.5) * _HorizontalShake;
                float drift = sin(jump + _ColorDrift.y) * _ColorDrift.x;

                float3 src1 = Digital(frac(float2(u + jitter + shake, jump)));
                float3 src2 = Digital(frac(float2(u + jitter + shake + drift, jump)));

                return fixed4(src1.r, src2.g, src1.b, 1);
            }
            ENDCG
        }
    }
}
