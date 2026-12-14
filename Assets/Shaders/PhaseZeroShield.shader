Shader "Ben10/PhaseZero/CrystalShield"
{
    Properties
    {
        _BaseColor ("Shield Color (HDR)", Color) = (0.15, 1.0, 0.62, 1)
        _Impact ("Absorption Flash", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ShieldForward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Impact;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDirection = normalize(GetWorldSpaceViewDir(input.positionWS));
                float fresnel = pow(1.0 - saturate(dot(normalize(input.normalWS), viewDirection)), 2.4);
                float lattice = pow(saturate(sin(input.positionWS.y * 18.0 + _Time.y * 2.5) *
                    sin(input.positionWS.x * 18.0) * sin(input.positionWS.z * 18.0)), 3.0);
                float alpha = saturate(0.055 + fresnel * 0.52 + lattice * 0.16 + _Impact * 0.3);
                float3 color = _BaseColor.rgb * (0.5 + fresnel * 1.4 + lattice + _Impact * 1.8);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
