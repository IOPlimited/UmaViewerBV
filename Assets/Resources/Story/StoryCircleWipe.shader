Shader "UI/StoryCircleWipe"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Params ("Target XY, centering, radius", Vector) = (0.5, 0.5, 1, 1)
        _Aspect ("Viewport aspect", Float) = 1
        _EdgeWidth ("Edge width", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Params;
            float _Aspect, _EdgeWidth;

            fixed4 frag(v2f_img i) : SV_Target
            {
                // Story uses the fitted viewport, with radius in half-diagonals.
                float2 center = lerp(_Params.xy, float2(0.5, 0.5), _Params.z);
                float2 size = float2(_Aspect, 1.0);
                float distance = 2.0 * length((i.uv - center) * size) / length(size);
                float alpha = saturate((distance - _Params.w) / max(0.001, _EdgeWidth));
                return fixed4(0, 0, 0, alpha);
            }
            ENDCG
        }
    }
}
