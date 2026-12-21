Shader "UmaViewer/Story/FaceCutout"
{
    Properties {
        [PerRendererData] _MainTex ("Mask", 2D) = "white" {}
        _MaskedTex ("Character", 2D) = "black" {}
        _CutOffAlpha ("Alpha cutoff", Float) = 0.9
    }
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            sampler2D _MainTex, _MaskedTex;
            float _CutOffAlpha;
            Output vert(Input input) {
                Output output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }
            fixed4 frag(Output input) : SV_Target {
                clip(tex2D(_MainTex,input.uv).a - _CutOffAlpha);
                return tex2D(_MaskedTex,input.uv);
            }
            ENDCG
        }
    }
}
