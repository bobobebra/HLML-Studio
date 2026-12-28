// ============================================================================
// HLML Studio 0.13 - heat distortion for the normal camera (post pass).
// Appended after the installed game's shaders.hlsl and compiled as ps_5_0 with
// entry HLPost. Output is identical to the stock PPost path when no heat-marked
// local light is present or when a news camera mode (md 1/2/3) is active.
//
// Heat markers: injected fire lights use LD[k].w < -1.5 (omni) and store a
// positive weight (0..1) in LC[k].w; stock omni lights keep LC[k].w <= 0.
// No new bindings, no cbuffer changes. The post pass must have NoiT (t6, used
// by N4) and the scene depth MSAA texture Dep (t9) bound, as the stock
// PostPass does not bind them itself.
//
// Coordinates: the post pass may draw to a window back buffer that is larger
// than the scaled scene render target (Scr.xy). Heat distortion therefore
// works in resolution-independent UV space, and the depth lookup maps uv
// directly into the depth-buffer pixel grid (uv * Scr.xy).
// ============================================================================

// Accumulates a small screen-space displacement (in UV units) from scrolling
// 2D noise around heat-marked lights. zScene is the opaque depth at this pixel
// (0 = none/far) and is used only to skip pixels on surfaces in front of the
// fire centre. Returns the summed displacement in UV units; heatMag is the
// total mask weight.
float2 HLP_HeatDistort(float2 uv, float aspect, float zScene, float timeSec, out float heatMag) {
    float2 disp = float2(0.0, 0.0);
    heatMag = 0.0;
    int nl = (int)Misc.x;
    [loop] for (int k = 0; k < LMAX; k++) {
        if (k >= nl) break;
        if (LD[k].w < -1.5 && LC[k].w > 0.001) {
            float4 c0 = mul(float4(LP[k].xyz, 1.0), VP);
            if (c0.w > 0.08) {
                float heat = saturate(LC[k].w);
                float rng = max(LP[k].w, 0.5);
                float3 toL = LP[k].xyz - Cam.xyz;
                float dist = length(toL);
                float3 fwd = toL / max(dist, 1e-4);
                // One-metre world offset perpendicular to the view ray gives
                // the exact local projection scale (roll and aspect included).
                float3 rv = Nrm(cross(fwd, float3(0.0, 1.0, 0.001)));
                float4 c1 = mul(float4(LP[k].xyz + rv, 1.0), VP);
                if (c1.w > 0.08) {
                    float2 ndc0 = c0.xy / c0.w;
                    float2 ndc1 = c1.xy / c1.w;
                    // Metres -> vertical-UV units (aspect corrected).
                    float metersToUV = length((ndc1 - ndc0) * float2(0.5 * aspect, -0.5));
                    float radUV = rng * 0.52 * metersToUV;
                    // The game renders reversed-Z (depth cleared to 0 = far, nearer = larger),
                    // so a surface in front of the fire centre has zScene > lightZ.
                    float lightZ = c0.z / c0.w;
                    bool occluded = (zScene > 1e-6 && zScene > lightZ + max(0.0004, lightZ * 0.03));
                    if (radUV > 0.0015 && !occluded) {
                        radUV = min(radUV, 0.85);
                        float2 cUV = ndc0 * float2(0.5, -0.5) + 0.5;
                        cUV.y -= 0.34 * radUV;          // heat rises: bias mask upward
                        float2 q = float2((uv.x - cUV.x) * aspect, uv.y - cUV.y);
                        q.y *= (q.y < 0.0) ? 0.72 : 1.22; // longer plume above the source
                        float r = length(q) / max(radUV, 1e-4);
                        if (r < 1.0) {
                            float m = 1.0 - r;
                            m = m * m * (3.0 - 2.0 * m);
                            m *= m;
                            float cellUV = clamp(radUV * 0.40, 0.007, 0.060);
                            float2 nuv = float2(uv.x * aspect, uv.y) / cellUV + float2(17.3 * (float)k, timeSec * 2.4);
                            float4 a = N4(nuv);
                            float4 b = N4(nuv * 1.87 + a.xy * 1.35 + float2(5.1, timeSec * 0.9 + 3.3));
                            float2 v = float2(a.x - a.z, a.y - a.w) + 0.55 * float2(b.y - b.w, b.z - b.x);
                            disp += float2(v.x / max(aspect, 1e-3), v.y) * (m * heat);
                            heatMag += m * heat;
                        }
                    }
                }
            }
        }
    }
    return disp;
}

float4 HLPost(Q i) : SV_Target {    // Mat: which news camera (0 none, 1 security, 2 phone, 3 helicopter), signal lost, picture number, light gain or half the width of the phone
    float2 uv = i.uv, q = uv - .5; float md = Mat.x, side = 0;
    if (md == 1) {    // a cheap lens and few lines
        uv = .5 + q * (.925 + dot(q, q) * .26); float tear = hash(float2(floor(uv.y * 21), Mat.z)); uv.x += (step(.985, tear) * .012 + Mat.y * (tear - .5) * .5); uv = (floor(uv * float2(704, 396)) + .5) / float2(704, 396);
    } else if (md == 2 && abs(q.x) > Mat.w) { side = 1; uv = .5 + q * .42; }

    // Heat distortion applies to the plain camera view only (md == 0).
    float2 suv = uv;        // coordinate used for the scene sample (T0)
    float2 caUV = float2(0.0, 0.0);
    [branch] if (md == 0) {
        int2 hp = clamp((int2)(i.uv * Scr.xy), int2(0, 0), (int2)max(Scr.xy - 1.0, 1.0));
        float zs = Dep.Load(hp, 0);
        float aspect = Scr.x / max(Scr.y, 1.0);
        float hm = 0.0;
        float2 dispUV = HLP_HeatDistort(i.uv, aspect, zs, Cam.w, hm);
        if (hm > 1e-4) {
            // Small amplitude cap in vertical-UV units (~0.34% of picture height).
            float maxAmpV = clamp(Scr.y * 0.0034, 1.2, 4.2) / max(Scr.y, 1.0);
            float dlV = length(dispUV * float2(aspect, 1.0));
            // Soft cap: small offsets pass through, strong ones saturate at maxAmpV.
            dispUV *= maxAmpV * (1.0 - exp(-dlV)) / max(dlV, 1e-5);
            suv = clamp(uv + dispUV, float2(0.0, 0.0), float2(1.0, 1.0));
            float heatMag = saturate(length(dispUV * float2(aspect, 1.0)) / max(maxAmpV, 1e-5));
            float strong = saturate((heatMag - 0.45) * 2.0);
            caUV = dispUV * (0.45 * strong);    // subtle chromatic split only in strong heat
        }
    }

    float3 c;
    if (side > 0) { c = 0; [unroll] for (int k = 0; k < 16; k++) { float a = k * 2.4, r = .021 * Sq(k + .5); c += min(T0.SampleLevel(Lin, uv + float2(cos(a) * .5625, sin(a)) * r, 0).rgb * AmbU.w, 1.3); } c /= 16; }
    else {
        if (dot(caUV, caUV) > 1e-12) {
            float3 base = T0.SampleLevel(Lin, suv, 0).rgb * AmbU.w;
            float rch = T0.SampleLevel(Lin, suv + caUV, 0).r * AmbU.w;
            float bch = T0.SampleLevel(Lin, suv - caUV, 0).b * AmbU.w;
            c = float3(rch, base.g, bch);
        } else {
            c = T0.SampleLevel(Lin, suv, 0).rgb * AmbU.w;
        }
        [branch] if (Bad(c)) { float3 sum = 0; float num = 0; [unroll] for (int k = 0; k < 8; k++) { float a = k * .7854; float3 e = T0.SampleLevel(Lin, suv + float2(cos(a), sin(a)) * 3 / Scr.xy, 0).rgb * AmbU.w; if (!Bad(e)) { sum += e; num++; } } c = num > 0 ? sum / num : 0; }
    }
    [branch] if (Emi.x > .5 && side <= 0) {
        if (md == 0) { float2 e = 1 / Scr.xy; float3 a = T0.SampleLevel(Lin, suv + float2(e.x, 0), 0).rgb, b = T0.SampleLevel(Lin, suv - float2(e.x, 0), 0).rgb, g = T0.SampleLevel(Lin, suv + float2(0, e.y), 0).rgb, h = T0.SampleLevel(Lin, suv - float2(0, e.y), 0).rgb; float3 lo = min(min(a, b), min(g, h)) * AmbU.w, hi = max(max(a, b), max(g, h)) * AmbU.w, sh = c + (c - (a + b + g + h) * .25 * AmbU.w) * .45; if (!Bad(sh)) c = clamp(sh, min(lo, c), max(hi, c)); }
        float3 gl = T4.SampleLevel(Lin, uv, 0).rgb * .055 + T5.SampleLevel(Lin, uv, 0).rgb * .085 + CldT.SampleLevel(Lin, uv, 0).rgb * .30 * (1 - AmbD.w); if (!Bad(gl)) c += gl;
    }
    if (md == 1 || md == 3) c = c * Mat.w; else if (md == 2) c = c * (1 + .7 * SunC.w); [branch] if (Emi.x > .5 && md == 0) c = Film(c * 1.12); else c = Aces(c * .82); float l = dot(c, float3(.3, .59, .11)); c = lerp(l, c, 1.06); [branch] if (Emi.x > .5 && md == 0) { c *= lerp(float3(.95, 1.0, 1.06), float3(1.035, 1.0, .945), smoothstep(.02, .55, l)); } float2 p = i.uv - .5; c *= 1 - dot(p, p) * .30; c = Pw(saturate(c), 1 / 2.2);
    if (md == 1) {
        l = dot(c, float3(.3, .59, .11)); c = lerp(l.xxx, c, .16) * float3(.95, 1.02, .98); c = saturate((c - .5) * 1.12 + .52) * .90 + .05; float ln = frac(i.uv.y * 396); c *= .90 + .10 * smoothstep(0, .5, ln) * smoothstep(1, .5, ln) * 4; c += (hash(floor(i.uv * float2(704, 396)) + Mat.z * 7.31) - .5) * (.075 + .07 * SunC.w); c *= 1 - dot(p, p) * .55; float bar = frac(i.uv.y * .7 - Mat.z * .011); c += .025 * smoothstep(.10, 0, abs(bar - .5));
        float st = hash(floor(i.uv * float2(352, 198)) + Mat.z * 3.7); c = lerp(c, st * .55 + .08, Mat.y * .93);
    } else if (md == 2) { if (side > 0) c = c * .34; else { l = dot(c, float3(.3, .59, .11)); c = saturate(lerp(l.xxx, c, 1.12)); c = saturate((c - .5) * 1.07 + .5); c += (hash(i.pos.xy * .5 + Mat.z) - .5) * (.018 + .05 * SunC.w); float ed = (abs(p.x) - Mat.w) * Scr.x; c *= saturate(-ed / 2); } }
    else if (md == 3) { l = dot(c, float3(.3, .59, .11)); c = lerp(l.xxx, c, .92) * .97 + .015; }
    c += (hash(i.pos.xy + frac(Cam.w) * 60) - .5) / 255; c = lerp(c, Ext.rgb, Ext.w); return float4(c, 1);
}
