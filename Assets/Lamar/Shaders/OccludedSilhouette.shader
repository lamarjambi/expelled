// Flat silhouette that only appears where the character is hidden behind scene geometry.
// Does its own occlusion test against the camera depth texture, so it works at any render event
// (the RenderObjects depth test only works while the scene depth buffer is still bound).
Shader "Expelled/Occluded Silhouette"
{
    Properties
    {
        _BaseColor ("Color", Color) = (0.78, 0.51, 0.19, 1)
        _DepthBias ("Depth Bias", Range(0, 0.01)) = 0.0005
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "OccludedSilhouette"
            Tags { "LightMode"="UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _DepthBias;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings  { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneZ = SampleSceneDepth(uv);   // raw depth of whatever the opaque pass drew here
                float fragZ = i.positionCS.z;          // raw depth of this character fragment
            #if UNITY_REVERSED_Z
                bool occluded = fragZ < sceneZ - _DepthBias;
            #else
                bool occluded = fragZ > sceneZ + _DepthBias;
            #endif
                clip(occluded ? 1 : -1);
                return _BaseColor;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
