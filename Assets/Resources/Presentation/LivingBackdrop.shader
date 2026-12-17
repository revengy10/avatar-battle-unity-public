Shader "AvatarBattle/LivingBackdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("Backdrop", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Theme ("Theme", Float) = 0
        _MotionTime ("Motion time", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off Lighting Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Color;
            float _Theme, _MotionTime;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) {
                v2f o; o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv; o.color = v.color * _Color; return o;
            }
            float noise(float2 p) {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
                float b = frac(sin(dot(cell + float2(1,0), float2(127.1, 311.7))) * 43758.5453);
                float c = frac(sin(dot(cell + float2(0,1), float2(127.1, 311.7))) * 43758.5453);
                float d = frac(sin(dot(cell + 1, float2(127.1, 311.7))) * 43758.5453);
                return lerp(lerp(a,b,f.x),lerp(c,d,f.x),f.y);
            }
            float patch(float2 uv, float2 center, float2 radius) {
                return 1 - smoothstep(.45, 1, length((uv-center)/radius));
            }
            float4 frag(v2f i) : SV_Target {
                float2 uv = i.uv;
                float t = _MotionTime;
                float4 original = tex2D(_MainTex, uv);
                // Keep the painted fighting platform rigid (ground is at uv.y=.32).
                float aboveFloor = smoothstep(.36, .48, uv.y);
                float sides = 1 - smoothstep(.25, .43, min(uv.x, 1-uv.x));
                float light = 1;
                if (_Theme > .5 && _Theme < 1.5) {
                    // Only green leaf clusters move; brown trunks, ruins and floor stay rigid.
                    float foliage = smoothstep(.012, .065, original.g - original.r);
                    float crowns = patch(uv, float2(.30,.68), float2(.15,.18)) +
                        patch(uv, float2(.69,.76), float2(.15,.17)) +
                        patch(uv, float2(.07,.84), float2(.10,.22)) +
                        patch(uv, float2(.94,.77), float2(.08,.24));
                    float wind = sin(t * .48 + uv.y * 7) + .22 * sin(t * .91 + uv.x * 17);
                    uv.x += wind * .00165 * saturate(crowns) * foliage * aboveFloor;
                } else if (_Theme > 1.5) {
                    float hot = smoothstep(.2, .48, original.r - original.b) * smoothstep(.08,.3,original.g);
                    float lava = hot * smoothstep(.32,.37,uv.y);
                    // Advect an elongated current down the luminous veins. Cool basalt stays fixed.
                    float current = noise(float2(uv.x * 145, uv.y * 26 + t * .82));
                    float eddy = noise(float2(uv.x * 72 + current, uv.y * 41 + t * 1.15));
                    uv.y += (current - .5) * .005 * lava;
                    light += ((current - .5) * .37 + (eddy - .5) * .16) * lava;
                } else {
                    // Thin waterfall regions in the painted valley, separate from stone towers.
                    float falls = patch(uv,float2(.335,.65),float2(.015,.10)) +
                                  patch(uv,float2(.811,.53),float2(.014,.12));
                    float water = saturate(falls) * smoothstep(.025,.12,original.b-original.r);
                    uv.y += sin(uv.y * 130 + t * 2.8) * .0012 * water;
                    light += water * .06 * sin(uv.y * 180 + t * 4);
                }
                float4 c = tex2D(_MainTex, saturate(uv));
                c.rgb *= light;
                // Two slow cloud scales avoid a visibly repeating sine-wave overlay.
                float mist = noise(float2(uv.x * 6 - t * .018, uv.y * 14)) * .65 +
                             noise(float2(uv.x * 13 + t * .011, uv.y * 23)) * .35;
                float valley = aboveFloor * (1-smoothstep(.58,.83,uv.y)) * (1-sides);
                float3 haze = _Theme > 1.5 ? float3(.48,.22,.12) :
                    _Theme > .5 ? float3(.3,.45,.40) : float3(.32,.42,.56);
                c.rgb = lerp(c.rgb, haze, smoothstep(.25,.75,mist) * valley * .075);
                if (_Theme > .5 && _Theme < 1.5) {
                    // A shallow fog bank passes behind the separate shrine layer.
                    float veil = noise(float2(uv.x * 8 - t * .028, uv.y * 19));
                    float height = uv.y - (.485 + veil * .035);
                    float band = 1 - smoothstep(.008, .065, abs(height));
                    c.rgb = lerp(c.rgb, float3(.41,.54,.49), band * veil * .12);
                }
                return c * i.color;
            }
            ENDCG
        }
    }
}
