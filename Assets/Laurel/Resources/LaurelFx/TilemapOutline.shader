Shader "Laurel/TilemapOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OutlineColor ("Outline Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            fixed4 _Color;
            fixed4 _OutlineColor;
            float _LaurelTileOutline;
            float _LaurelTileOutlineThickness;
            float _LaurelTileOutlineAlpha;

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, IN.texcoord) * IN.color;
                if (c.a <= 0.1)
                    discard;

                if (_LaurelTileOutline > 0.5)
                {
                    int r = clamp((int)round(_LaurelTileOutlineThickness), 1, 3);
                    float2 t = _MainTex_TexelSize.xy;
                    bool isEdge = false;
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        if (abs(dx) > r) continue;
                        for (int dy = -3; dy <= 3; dy++)
                        {
                            if (abs(dy) > r) continue;
                            if (dx == 0 && dy == 0) continue;
                            if (abs(dx) + abs(dy) > r + 1) continue;
                            if (tex2D(_MainTex, IN.texcoord + float2(dx, dy) * t).a <= 0.1)
                            {
                                isEdge = true;
                                break;
                            }
                        }
                        if (isEdge) break;
                    }
                    if (isEdge)
                    {
                        float alpha = saturate(_LaurelTileOutlineAlpha) * _OutlineColor.a;
                        c.rgb = lerp(c.rgb, _OutlineColor.rgb, alpha);
                    }
                }

                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
