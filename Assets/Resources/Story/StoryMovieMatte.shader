Shader "UI/StoryMovieMatte"
{
    Properties
    {
        [PerRendererData] _MainTex ("Packed video", 2D) = "black" {}
        _Stacked ("Vertical stack", Float) = 0
        _DstBlend ("Destination blend", Float) = 10
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha [_DstBlend]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Stacked;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 size = lerp(float2(.5,1), float2(1,.5), _Stacked);
                float2 uv = i.uv * size;
                fixed3 rgb = tex2D(_MainTex, uv + float2(0,1-size.y)).rgb;
                half matte = tex2D(_MainTex, uv + float2(1-size.x,0)).r;
                #ifndef UNITY_COLORSPACE_GAMMA
                matte = LinearToGammaSpaceExact(matte);
                #endif
                return fixed4(rgb, matte);
            }
            ENDCG
        }
    }
}
