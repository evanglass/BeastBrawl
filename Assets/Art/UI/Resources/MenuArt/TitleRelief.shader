Shader "Feral Fighter/Title Relief"
{
    Properties
    {
        [PerRendererData] _MainTex ("Title Sprite", 2D) = "white" {}
        _Shadow ("Ambient Light", Range(0, 1)) = .48
        _SpotIntensity ("Spot Intensity", Range(0, 2)) = 1.08
        _Relief ("Relief Strength", Range(0, 3)) = 1.25
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }

        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Vertex
            {
                float4 position : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            half _Shadow, _SpotIntensity, _Relief;

            Varyings vert(Vertex input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            // The original painted shadows serve as a height map. Keep transparent
            // pixels out of the normal calculation to avoid a halo at the silhouette.
            half heightAt(float2 uv, half centerHeight)
            {
                half4 paint = tex2D(_MainTex, uv);
                half height = sqrt(dot(paint.rgb, half3(.2126, .7152, .0722)));
                return lerp(centerHeight, height, paint.a);
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 paint = tex2D(_MainTex, input.uv);
                half height = sqrt(dot(paint.rgb, half3(.2126, .7152, .0722)));
                float2 texelX = float2(_MainTex_TexelSize.x, 0);
                float2 texelY = float2(0, abs(_MainTex_TexelSize.y));
                half dx = heightAt(input.uv + texelX, height) - heightAt(input.uv - texelX, height);
                half dy = heightAt(input.uv + texelY, height) - heightAt(input.uv - texelY, height);
                half3 normal = normalize(half3(-dx * _Relief, -dy * _Relief, 1));

                // A wide pool of light spans both rows of lettering.
                float2 offset = input.uv - float2(.5, .53);
                half distanceFromCenter = length(offset / float2(.95, .94));
                half spot = 1 - smoothstep(.34, 1, distanceFromCenter);
                half3 lightDirection = normalize(half3(-offset.x - .22, -offset.y + .42, .65));
                half relief = dot(normal, lightDirection) - lightDirection.z;
                half3 warmLight = half3(1.12, 1.01, .88);
                half3 lighting = _Shadow + spot * warmLight * max(0, _SpotIntensity + 1.3 * relief);

                half alpha = paint.a * input.color.a;
                return half4(paint.rgb * lighting * input.color.rgb * alpha, alpha);
            }
            ENDCG
        }
    }

    Fallback "UI/Default"
}
