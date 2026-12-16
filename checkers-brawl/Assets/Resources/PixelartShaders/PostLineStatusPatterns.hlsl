#ifndef CHECKERS_POSTLINE_STATUS_PATTERNS
#define CHECKERS_POSTLINE_STATUS_PATTERNS
// Only the experimental opt-in variant reads these arrays. Ordinary scenes keep the existing four line classes.
// Opt-in ID table: stroke, two colors, height span + band enable/period, and band color.
TEXTURE2D(_PostLineStyles);
float _PostLineStyleTime;

float3 PostLineSpectrum(float hue)
{
    // Artist palette, rather than raw electric HSV blue/green. Hard quantization happens separately.
    float3 rgb = saturate(abs(frac(hue + float3(1.0, 0.666667, 0.333333)) * 6.0 - 3.0) - 1.0);
    return 0.16 + rgb * 0.75;
}

// Four-by-four ordered comparison on the *art canvas*: palette steps, not transparent holes.
float PostLineBenchOrdered4(int2 pixel)
{
    int x=pixel.x & 3;
    int y=pixel.y & 3;
    int low=(((x ^ y) & 1) << 1) | (y & 1);
    int high=((((x >> 1) ^ (y >> 1)) & 1) << 1) | ((y >> 1) & 1);
    return (4.0*low+high+0.5)/16.0;
}

float3 PostLineApplyLockBands(float3 color,int id,int2 canvas,float4 zone)
{
    if (zone.z<=0.0 || !PostLineIsObject(id) || PostLineNoOutline(id)
        || PostLineIsUnderwater(id)) return color;
    float4 dye=LOAD_TEXTURE2D(_PostLineStyles,int2(id,4));
    // A screen-oriented stencil; only the visible center ID above clips it.
    // Project onto the unit normal so spacing and width are measured in actual canvas pixels.
    float period=max(6.0,zone.w);
    float along=(float(canvas.x+canvas.y)+1.0)*.70710678;
    float centerDistance=abs(frac(along/period)-.5)*period;
    float stripe=1.0-step(.195*period,centerDistance);
    return lerp(color,dye.rgb,stripe*saturate(zone.z*dye.a));
}

void PostLineApplyStatus(inout float3 result, inout float alpha, int id, float3 world,
    float inward,int2 pixel)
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
    if (mode.x > 1.5 && mode.x < 2.5) // soft grey current with stable black and white endpoints
    {
        float2 y=LOAD_TEXTURE2D(_PostLineStyles,int2(id,3)).xy;
        float height=saturate((world.y-y.x)/max(.001,y.y-y.x));
        // A travelling diagonal wave moves the intermediate greys. Multiplying by the
        // height envelope preserves black and white together even in a single still frame.
        float wave=cos(phase*6.2831853);
        float flowing=saturate(height+height*(1.0-height)*1.08*wave);
        float ramp=flowing*flowing;
        paint=lerp(low,high.rgb,ramp);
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
    else if (mode.x > 5.5 && mode.x < 6.5) // directional scanning bands
    {
        float scan = step(0.12, phase) * (1.0 - step(0.38, phase));
        paint = lerp(low, high.rgb, scan);
        strength *= lerp(0.76, 1.0, scan);
    }
    else if (mode.x > 6.5 && mode.x < 9.5)
    {
        float4 zone=LOAD_TEXTURE2D(_PostLineStyles,int2(id,3));
        float h=saturate((world.y-zone.x)/max(.001,zone.y-zone.x));
        // Height ramp, travelling soft band, or a quantized/dithered version of the height ramp.
        float t=smoothstep(0.0,1.0,h);
        if (mode.x > 7.5 && mode.x < 8.5)
        {
            float sweep=frac((world.x-world.z)*.13+h*.97-_PostLineStyleTime*mode.z);
            t=.5-.5*cos(sweep*6.2831853);
            t=smoothstep(.12,.89,t);
        }
        if (mode.x > 8.5)
        {
            float level=4.0*t;
            t=(floor(level)+step(PostLineBenchOrdered4(pixel),frac(level)))*.25;
        }
        paint=lerp(low,high.rgb,t);
    }
    else if (mode.x > 10.5 && mode.x < 11.5) // rarity hue family plus one short travelling white sweep
    {
        float beat=.5-.5*cos((_PostLineStyleTime*.23+float(id)*.137)*6.2831853);
        paint=lerp(high.rgb,low,beat);
        float march=frac(dot(world,float3(.21,.19,-.17))-_PostLineStyleTime*.30);
        float flash=1.0-smoothstep(.021,.056,abs(march-.5));
        paint=lerp(paint,float3(1,1,1),flash*.94);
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
