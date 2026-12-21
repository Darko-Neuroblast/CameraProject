// Copies the webcam image into a small upright render texture for hand tracking.
// One pass does rotation, selfie mirroring, vertical-flip correction and downscaling on the GPU.
Shader "Hidden/HandHunt/CamBlit"
{
  Properties
  {
    _MainTex ("Texture", 2D) = "white" {}
  }
  SubShader
  {
    Cull Off ZWrite Off ZTest Always

    Pass
    {
      CGPROGRAM
      #pragma vertex vert_img
      #pragma fragment frag
      #include "UnityCG.cginc"

      sampler2D _MainTex;
      // 2x2 matrix (row-major: xy = first row, zw = second row) that maps a centered
      // output uv to a centered source uv.
      float4 _Xform;
      // 1 = draw a test pattern (white top half, black bottom half) used to detect
      // the row order of GPU readback on this device.
      float _Probe;

      fixed4 frag (v2f_img i) : SV_Target
      {
        if (_Probe > 0.5)
        {
          return i.uv.y > 0.5 ? fixed4(1, 1, 1, 1) : fixed4(0, 0, 0, 1);
        }
        float2 c = i.uv - 0.5;
        float2 s = float2(dot(_Xform.xy, c), dot(_Xform.zw, c)) + 0.5;
        return tex2D(_MainTex, s);
      }
      ENDCG
    }
  }
}
