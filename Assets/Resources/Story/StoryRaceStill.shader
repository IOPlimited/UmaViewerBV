Shader "Hidden/StoryRace/Still"
{
    Properties
    {
        _MainTex ("Current", 2D) = "white" {}
        _NextTex ("Incoming", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry-100" "RenderType"="Opaque" }
        Cull Off ZWrite On ZTest LEqual
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _NextTex;
            float4 _Crop, _NextCrop;
            float4 _Background, _PaddingColor, _NextPaddingColor;
            float _VerticalPadding, _NextPadding, _Mix;
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }
            half3 paint(half4 image, float y, float padding, half4 border)
            {
                half3 rgb = lerp(_Background.rgb, image.rgb, image.a);
                return lerp(rgb, border.rgb, step(1.0 - padding, abs(y * 2.0 - 1.0)) * border.a);
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 a = tex2D(_MainTex, saturate(i.uv * _Crop.xy + _Crop.zw));
                half4 b = tex2D(_NextTex, saturate(i.uv * _NextCrop.xy + _NextCrop.zw));
                return half4(lerp(paint(a, i.uv.y, _VerticalPadding, _PaddingColor),
                                  paint(b, i.uv.y, _NextPadding, _NextPaddingColor), _Mix), 1);
            }
            ENDHLSL
        }
    }
}
