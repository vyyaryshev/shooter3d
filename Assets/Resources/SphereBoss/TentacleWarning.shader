Shader "Shooter3D/TentacleWarning"
{
    Properties
    {
        _Progress("Warning progress",Range(0,1))=0
        _Opacity("Opacity",Range(0,1))=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1,-1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _Opacity;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;output.positionCS=TransformObjectToHClip(input.positionOS.xyz);output.uv=input.uv;return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                float radius=length(input.uv-.5)*2;
                clip(1-radius);
                float border=smoothstep(.84,.9,radius);
                float pulse=.8+.2*sin(_Time.y*9);
                float advancing=1-smoothstep(_Progress-.025,_Progress+.025,radius);
                float alpha=(.16+.18*advancing+.6*border)*pulse*_Opacity;
                return half4(1,.015+.08*border,.015,alpha);
            }
            ENDHLSL
        }
    }
}
