// Draws the linked room's camera image in screen space, so the doorway looks straight through.
Shader "KNOCK/Portal"
{
    Properties { _MainTex ("View", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.screen = ComputeScreenPos(o.pos); return o; }
            fixed4 frag (v2f i) : SV_Target { return tex2D(_MainTex, i.screen.xy / i.screen.w); }
            ENDCG
        }
    }
}
