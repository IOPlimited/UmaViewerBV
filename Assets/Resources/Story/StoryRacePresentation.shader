Shader "UI/StoryRacePresentation"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _Stencil ("Stencil Reference", Float) = 0
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ STORY_RACE_FXAA
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/PostProcessing/Common.hlsl"
            TEXTURE2D_X(_MainTex);
            float4 _MainTex_TexelSize;
            struct RaceVaryings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half weight : TEXCOORD1; };
            RaceVaryings vert(float3 position : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                RaceVaryings output;
                output.position = TransformObjectToHClip(position);
                output.uv = uv;
                output.weight = color.a;
                return output;
            }
            half4 frag(RaceVaryings input) : SV_Target
            {
                half3 rgb = SAMPLE_TEXTURE2D_X(_MainTex, sampler_LinearClamp, input.uv).rgb;
                #if defined(STORY_RACE_FXAA)
                    float4 size = abs(_MainTex_TexelSize.zwxy);
                    rgb = ApplyFXAA(rgb, input.uv, int2(input.uv * size.xy), size, _MainTex, 1.0, 1.0);
                #endif
                // As in GachaPresentation, the camera has already composited the scene.
                // Only the UI transition controls opacity between the two cameras.
                return half4(rgb, input.weight);
            }
            ENDHLSL
        }
    }
}
