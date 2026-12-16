#ifndef CHECKERS_POSTLINE_STATUS_PATTERNS
#define CHECKERS_POSTLINE_STATUS_PATTERNS
// Only the experimental opt-in variant reads these arrays. Ordinary scenes keep the existing four line classes.
// One narrow point table (renderer ID x 3); raw signed speed remains representable.
TEXTURE2D(_PostLineStyles);
float _PostLineStyleTime;

float3 PostLineSpectrum(float hue)
{
    // Artist palette, rather than raw electric HSV blue/green. Hard quantization happens separately.
    float3 rgb = saturate(abs(frac(hue + float3(1.0, 0.666667, 0.333333)) * 6.0 - 3.0) - 1.0);
    return 0.16 + rgb * 0.75;
}

void PostLineApplyStatus(inout float3 result, inout float alpha, int id, float3 world, float inward)
{
    if (!PostLineIsObject(id) || PostLineNoOutline(id) || PostLineIsUnderwater(id)) return;
    float4 mode = LOAD_TEXTURE2D(_PostLineStyles,int2(id,0)); // mode, strength, signed speed, wavelength
    if (mode.x < 0.5 || mode.y <= 0.0) return;
    float4 high = LOAD_TEXTURE2D(_PostLineStyles,int2(id,1));
    float4 dark = LOAD_TEXTURE2D(_PostLineStyles,int2(id,2));
    float3 low = dark.rgb;
    // Round only the travelling wave, never the position; this is tied to world points, not the screen.
    float phase = frac(dot(world, float3(0.72, 0.62, -0.33)) * mode.w - _PostLineStyleTime * mode.z);
    float3 paint = high.rgb;
    float strength = mode.y;
    if (mode.x > 1.5 && mode.x < 2.5) // wide black/white steps with a short narrow strip
    {
        float zebra = step(0.36, phase) * (1.0 - step(0.68, phase) * (1.0 - step(0.77, phase)));
        paint = lerp(high.rgb, low, zebra);
    }
    else if (mode.x > 2.5 && mode.x < 3.5) // six-colour current with a moving reflected white edge
    {
        paint = lerp(PostLineSpectrum(floor(phase * 12.0) / 12.0), high.rgb, step(0.86, phase) * 0.72);
        if (dark.a < 0.5)
            paint = lerp(low, high.rgb, step(0.45, phase));
    }
    else if (mode.x > 3.5 && mode.x < 4.5) // keyed short/long dashes (locked and warning)
    {
        float key = step(0.11, phase) * (1.0 - step(0.42, phase))
                  + step(0.67, phase) * (1.0 - step(0.81, phase));
        paint = lerp(low, high.rgb, key);
        strength *= lerp(0.56, 1.0, key);
    }
    else if (mode.x > 4.5 && mode.x < 5.5) // breathe, never flash fully blank
    {
        float breathe = 0.63 + 0.37 * sin(_PostLineStyleTime * 6.283185 * mode.z) * 0.5 + 0.185;
        paint = lerp(low, high.rgb, breathe);
        strength *= breathe;
    }
    else if (mode.x > 5.5) // directional scanning bands
    {
        float scan = step(0.12, phase) * (1.0 - step(0.38, phase));
        paint = lerp(low, high.rgb, scan);
        strength *= lerp(0.76, 1.0, scan);
    }
    strength *= lerp(1.0, high.a, inward);
    if (strength <= 0.0) return;
    if (alpha <= 0.0)
    {
        result = paint;
        alpha = strength;
    }
    else
    {
        result = lerp(result, paint, strength);
        alpha = max(alpha, strength);
    }
}
#endif
