// Outline okolo spritu - funguje pre UI Image aj pre SpriteRenderer.
// Princíp: pri každom pixeli sa pozrieme na 8 susedov (vo vzdialenosti _OutlineThickness pixelov).
// Ak je pixel priehľadný, ale niektorý sused nie, sme na okraji postavy -> vykreslí sa _OutlineColor.
Shader "Custom/SpriteOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Outline)]
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _OutlineThickness ("Outline Thickness (pixely, 0 = vypnuty)", Range(0, 10)) = 2

        // Potrebné pre UI (masky, Stencil) - netreba meniť
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector][Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Outline"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize; // x = 1/šírka, y = 1/výška textúry (veľkosť jedného pixelu v UV)
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;

            fixed4 _OutlineColor;
            float _OutlineThickness;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(v.vertex);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            // Alfa textúry na posunutej pozícii
            float SampleAlpha(float2 uv, float2 offset)
            {
                return tex2D(_MainTex, uv + offset).a;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;

                // Pôvodný pixel spritu
                half4 tex = tex2D(_MainTex, uv) + _TextureSampleAdd;

                // Posun o _OutlineThickness pixelov (krok 3 z návodu)
                float2 o = _MainTex_TexelSize.xy * _OutlineThickness;

                // Najväčšia alfa spomedzi 8 susedov (krok 4 + 5)
                float neighborAlpha = 0;
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2( o.x,  0)));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2(-o.x,  0)));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2( 0,  o.y)));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2( 0, -o.y)));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2( o.x,  o.y) * 0.7071));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2(-o.x,  o.y) * 0.7071));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2( o.x, -o.y) * 0.7071));
                neighborAlpha = max(neighborAlpha, SampleAlpha(uv, float2(-o.x, -o.y) * 0.7071));

                // Pri hrúbke 0 je outline vypnutý
                neighborAlpha *= step(0.001, _OutlineThickness);

                // Maska outlinu = je tu sused, ale nie samotná postava (krok 5)
                float outlineMask = saturate(neighborAlpha - tex.a) * _OutlineColor.a;

                // Finálna farba (krok 6): na postave farba spritu (s tintom), na okraji farba outlinu
                // Sprite sa skladá "cez" outline. Keď outline nie je (outlineMask = 0),
                // ostane čistá farba spritu - aj na polopriehľadných okrajoch (inak tam presvital outline).
                half3 spriteRgb = tex.rgb * IN.color.rgb;
                float outlineA = outlineMask * (1 - tex.a);
                float outA = tex.a + outlineA;

                half4 color;
                color.rgb = (spriteRgb * tex.a + _OutlineColor.rgb * outlineA) / max(outA, 0.0001);
                color.a = outA * IN.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }

    Fallback "UI/Default"
}
