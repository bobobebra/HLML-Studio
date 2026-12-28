// ============================================================================
// HLML Studio 0.13 - volumetric fire / smoke extension for the particle pass.
// Appended after the installed game's shaders.hlsl and compiled as SM5:
//   HLVolumeVS : vs_5_0 (through D3DCompile)   entry: HLVolumeVS
//   HLVolumePS : ps_5_0 (through D3DCompile)   entry: HLVolumePS
// Macros (defaults allow standalone documentation/offline compiles):
//   HL_STEPS, HL_SHADOW_STEPS, HL_FIRE_DETAIL, HL_SMOKE_DETAIL
// Kinds 0..6 are forwarded to the stock VPuff/PPuff pair untouched.
// Kinds 7..13 are ray-marched volumes clipped to their depth-buffer surface.
// ============================================================================

#ifndef HL_STEPS
#define HL_STEPS 8
#endif
#ifndef HL_SHADOW_STEPS
#define HL_SHADOW_STEPS 2
#endif
#ifndef HL_FIRE_DETAIL
#define HL_FIRE_DETAIL 1
#endif
#ifndef HL_SMOKE_DETAIL
#define HL_SMOKE_DETAIL 1
#endif

#if HL_STEPS < 2
#undef HL_STEPS
#define HL_STEPS 2
#endif
#if HL_STEPS > 32
#undef HL_STEPS
#define HL_STEPS 32
#endif
#if HL_SHADOW_STEPS < 0
#undef HL_SHADOW_STEPS
#define HL_SHADOW_STEPS 0
#endif
#if HL_SHADOW_STEPS > 8
#undef HL_SHADOW_STEPS
#define HL_SHADOW_STEPS 8
#endif
#if HL_FIRE_DETAIL < 0
#undef HL_FIRE_DETAIL
#define HL_FIRE_DETAIL 0
#endif
#if HL_FIRE_DETAIL > 2
#undef HL_FIRE_DETAIL
#define HL_FIRE_DETAIL 2
#endif
#if HL_SMOKE_DETAIL < 0
#undef HL_SMOKE_DETAIL
#define HL_SMOKE_DETAIL 0
#endif
#if HL_SMOKE_DETAIL > 2
#undef HL_SMOKE_DETAIL
#define HL_SMOKE_DETAIL 2
#endif

// ---------------------------------------------------------------------------
// Small numeric helpers (prefixed to avoid collisions with the game shader).
// ---------------------------------------------------------------------------
float3 HLV_Nrm(float3 v, float3 fallback) {
    float d2 = dot(v, v);
    return d2 > 1e-12 ? v * rsqrt(d2) : fallback;
}

float3 HLV_Perp(float3 a) {
    float3 h = abs(a.y) < 0.92 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    return HLV_Nrm(cross(a, h), float3(1.0, 0.0, 0.0));
}

// Henyey-Greenstein phase normalised so that isotropic scattering equals 1.
float HLV_HG(float cosTheta, float g) {
    float g2 = g * g;
    float d = max(1.0 + g2 - 2.0 * g * cosTheta, 0.02);
    return (1.0 - g2) / (d * sqrt(d));
}

// ---------------------------------------------------------------------------
// Volume description shared by vertex and pixel stages so the proxy billboard
// and the ray-marched density domain can never disagree.
//   shape 0: ellipsoid centred on o with semi-axes rs (lateral) and ra (axial)
//   shape 1: cylinder anchored at o, unit axis ax, radius rs, slab [sMin,sMax]
// For kinds 8 (blast) and 13 (smoke) the ABI "length" field is the axial
// half-extent / vertical stretch in metres (FireSources passes radius*stretch).
// It is clamped to at least 0.80 / 0.78 of the lateral radius for safety.
// Kinds 7/10/11/12 use "length" as the flame / tail height from origin, and
// kind 9 uses "aux" purely as wind lean strength with axis = horizontal wind.
// ---------------------------------------------------------------------------
struct HLV_Ctx {
    int kind;
    int shape;
    float3 o;
    float3 ax;
    float3 e1;
    float3 e2;
    float rs;
    float ra;
    float sMin;
    float sMax;
    float R;
    float H;
    float age;
    float tm;
    float aux;
    float seed;
    float rate;
    float strength;
    float k0;
    float lean;
    float fadeR;
    float3 wind;
};

HLV_Ctx HLV_MakeCtx(int kind, float3 origin, float3 axisIn, float Rraw, float Lraw,
                    float ageIn, float strengthIn, float auxIn, float seedIn) {
    HLV_Ctx c;
    c.kind = kind;
    c.shape = 0;
    c.o = origin;
    c.R = max(Rraw, 0.01);
    c.H = max(Lraw, 0.01);
    c.age = max(ageIn, 0.0);
    c.aux = auxIn;
    c.seed = seedIn;
    c.strength = saturate(strengthIn);
    c.ra = c.R;
    c.rs = c.R;
    c.sMin = 0.0;
    c.sMax = 0.0;
    c.rate = 1.0;
    c.k0 = 1.0;
    c.lean = 0.0;
    c.wind = float3(0.0, 0.0, 0.0);
    c.fadeR = c.R + 0.10;
    float3 ax = HLV_Nrm(axisIn, float3(0.0, 1.0, 0.0));
    c.tm = Cam.w + seedIn * 3.7;

    [branch] if (kind == 7) {                 // FIRE_PLUME
        c.shape = 1;
        c.rs = 1.70 * c.R + 0.04 * c.H;
        c.sMin = -1.28 * c.R;
        c.sMax = 1.24 * c.H;
        c.rate = 0.64;
        c.k0 = 2.15 / max(c.R, 0.06);
        c.fadeR = c.R + 0.10;
    } else if (kind == 8) {                   // BLAST_FIREBALL
        c.shape = 0;
        c.rs = c.R;
        c.ra = max(c.H, 0.80 * c.R);
        c.rate = clamp(2.5 / sqrt(max(c.R, 0.30)), 0.45, 4.0) * 1.15;
        c.k0 = 2.85 / max(c.R, 0.06);
        c.fadeR = c.R + 0.10;
        c.tm = c.age;
    } else if (kind == 9) {                   // FUEL_POOL
        float3 wr = float3(axisIn.x, 0.0, axisIn.z);
        float wl = length(wr);
        c.wind = wl > 1e-4 ? wr / wl : float3(0.0, 0.0, 0.0);
        ax = float3(0.0, 1.0, 0.0);
        c.lean = clamp(auxIn, 0.0, 2.2);
        c.shape = 1;
        c.sMin = -0.03 * c.H;
        c.sMax = 1.66 * c.H;
        // Covers the ragged pool rim plus the full downwind shear at every height.
        c.rs = 1.64 * c.R + 0.62 * c.lean * 1.66 * c.H + 0.07 * c.H;
        c.rate = 1.18;
        c.k0 = 2.6 / max(c.H, 0.15);
        c.fadeR = max(0.35 * c.R, 0.60 * c.H) + 0.10;
        c.tm = Cam.w + seedIn * 5.3;
    } else if (kind == 10) {                  // ENGINE_FIRE
        c.shape = 1;
        c.rs = 1.72 * c.R + 0.04 * c.H;
        c.sMin = -1.28 * c.R;
        c.sMax = 1.22 * c.H;
        c.rate = 0.82;
        c.k0 = 2.35 / max(c.R, 0.06);
        c.fadeR = c.R + 0.10;
    } else if (kind == 11) {                  // BURNING_DEBRIS
        c.shape = 1;
        c.rs = 1.95 * c.R + 0.03 * c.H;
        c.sMin = -(1.35 * c.R + 0.02 * c.H);
        c.sMax = 1.05 * c.H + 0.15 * c.R;
        c.rate = 0.83;
        c.k0 = 2.40 / max(c.R, 0.04);
        c.fadeR = c.R + 0.18;
        c.tm = c.age + seedIn * 2.3;
    } else if (kind == 12) {                  // TREE_FIRE
        c.shape = 1;
        c.rs = 1.76 * c.R + 0.04 * c.H;
        c.sMin = -0.04 * c.H;
        c.sMax = 1.12 * c.H;
        c.rate = 1.18;
        c.k0 = 2.40 / max(c.R, 0.10);
        c.fadeR = c.R + 0.15;
        c.tm = Cam.w + seedIn * 6.1;
    } else {                                  // 13: SMOKE_VOLUME
        c.shape = 0;
        c.rs = c.R;
        c.ra = max(c.H, 0.78 * c.R);
        c.rate = clamp(1.50 / sqrt(max(c.R, 0.40)), 0.30, 2.6);
        c.k0 = 1.50 / max(c.R, 0.05);
        c.fadeR = c.R + 0.10;
        c.tm = Cam.w + seedIn * 5.9;
    }
    c.ax = ax;
    c.e1 = HLV_Perp(ax);
    if (kind == 7 || (kind >= 9 && kind <= 12)) {
        // Transport the X axis from vertical without switching reference axes in a gust.
        float inv = 1.0 / max(1.0 + ax.y, 0.0001);
        if (ax.y > -0.9999)
            c.e1 = float3(1.0 - ax.x * ax.x * inv, -ax.x, -ax.x * ax.z * inv);
        c.tm = c.age + seedIn * 3.7;
    }
    c.e2 = cross(ax, c.e1);
    return c;
}

float3 HLV_SupportCenter(HLV_Ctx c) {
    return c.shape == 0 ? c.o : c.o + c.ax * (0.5 * (c.sMin + c.sMax));
}

float HLV_SupportHalf(HLV_Ctx c, float3 n) {
    float na = dot(n, c.ax);
    [branch] if (c.shape == 0) {
        return sqrt(max(c.rs * c.rs * (1.0 - na * na) + c.ra * c.ra * na * na, 0.0));
    }
    float ha = 0.5 * (c.sMax - c.sMin);
    return ha * abs(na) + c.rs * sqrt(max(1.0 - na * na, 0.0));
}

float HLV_BoundRadius(HLV_Ctx c) {
    [branch] if (c.shape == 0) return max(c.rs, c.ra);
    return length(float2(c.rs, 0.5 * (c.sMax - c.sMin)));
}

bool HLV_CamInside(HLV_Ctx c, float3 E) {
    float3 rel = E - c.o;
    [branch] if (c.shape == 0) {
        float3 u = float3(dot(rel, c.e1) / max(c.rs, 1e-4), dot(rel, c.ax) / max(c.ra, 1e-4), dot(rel, c.e2) / max(c.rs, 1e-4));
        return dot(u, u) < 1.0;
    }
    float s = dot(rel, c.ax);
    float3 q = rel - c.ax * s;
    return dot(q, q) < c.rs * c.rs && s > c.sMin && s < c.sMax;
}

bool HLV_RayClip(HLV_Ctx c, float3 ro, float3 rd, out float t0, out float t1) {
    float3 rel = ro - c.o;
    t0 = 0.0; t1 = -1.0;
    [branch] if (c.shape == 0) {
        float irs = 1.0 / max(c.rs, 1e-4);
        float ira = 1.0 / max(c.ra, 1e-4);
        float3 o = float3(dot(rel, c.e1) * irs, dot(rel, c.ax) * ira, dot(rel, c.e2) * irs);
        float3 d = float3(dot(rd, c.e1) * irs, dot(rd, c.ax) * ira, dot(rd, c.e2) * irs);
        float A = max(dot(d, d), 1e-8);
        float B = dot(o, d);
        float C = dot(o, o) - 1.0;
        float disc = B * B - A * C;
        if (disc <= 0.0) return false;
        float sq = sqrt(max(disc, 0.0));
        t0 = (-B - sq) / A;
        t1 = (-B + sq) / A;
        return t1 > t0;
    }
    float sro = dot(rel, c.ax);
    float srd = dot(rd, c.ax);
    float3 q0 = rel - c.ax * sro;
    float3 qd = rd - c.ax * srd;
    float A = dot(qd, qd);
    float B = dot(q0, qd);
    float C = dot(q0, q0) - c.rs * c.rs;
    float tc0, tc1;
    if (A < 1e-8) {
        if (C > 0.0) return false;
        tc0 = -1e9; tc1 = 1e9;
    } else {
        float disc = B * B - A * C;
        if (disc <= 0.0) return false;
        float sq = sqrt(max(disc, 0.0));
        tc0 = (-B - sq) / A;
        tc1 = (-B + sq) / A;
    }
    float ts0, ts1;
    if (abs(srd) < 1e-6) {
        if (sro < c.sMin || sro > c.sMax) return false;
        ts0 = -1e9; ts1 = 1e9;
    } else {
        float u0 = (c.sMin - sro) / srd;
        float u1 = (c.sMax - sro) / srd;
        ts0 = min(u0, u1);
        ts1 = max(u0, u1);
    }
    t0 = max(tc0, ts0);
    t1 = min(tc1, ts1);
    return t1 > t0;
}

// Positive distance from an interior point to the proxy boundary along a unit dir.
float HLV_ExitDist(HLV_Ctx c, float3 p, float3 dir) {
    float3 rel = p - c.o;
    [branch] if (c.shape == 0) {
        float irs = 1.0 / max(c.rs, 1e-4);
        float ira = 1.0 / max(c.ra, 1e-4);
        float3 o = float3(dot(rel, c.e1) * irs, dot(rel, c.ax) * ira, dot(rel, c.e2) * irs);
        float3 d = float3(dot(dir, c.e1) * irs, dot(dir, c.ax) * ira, dot(dir, c.e2) * irs);
        float A = max(dot(d, d), 1e-8);
        float B = dot(o, d);
        float C = dot(o, o) - 1.0;
        float disc = B * B - A * C;
        if (disc <= 0.0) return 0.0;
        return max((-B + sqrt(max(disc, 0.0))) / A, 0.0);
    }
    float s = dot(rel, c.ax);
    float sd = dot(dir, c.ax);
    float3 q = rel - c.ax * s;
    float3 qd = dir - c.ax * sd;
    float sExit = 1e9;
    if (sd > 1e-6) sExit = min(sExit, (c.sMax - s) / sd);
    else if (sd < -1e-6) sExit = min(sExit, (c.sMin - s) / sd);
    float A = dot(qd, qd);
    if (A > 1e-8) {
        float B = dot(q, qd);
        float C = dot(q, q) - c.rs * c.rs;
        float disc = B * B - A * C;
        if (disc > 0.0) {
            float tExit = (-B + sqrt(max(disc, 0.0))) / A;
            if (tExit > 0.0) sExit = min(sExit, tExit);
        }
    }
    return clamp(sExit, 0.0, 1e5);
}

// ---------------------------------------------------------------------------
// Evolving 3D domain-warped turbulence built from the game's N34 texture noise.
//  lod < 0 : one octave (shadow taps)
//  lod = 0 : two octaves (Performance fire / smoke detail 0)
//  lod = 1 : three octaves
//  lod >=2 : four octaves (Ultra smoke / close hero fire detail)
// Each octave is advected at a different rate and its lateral coordinates are
// displaced by the coarser octave, so the field churns instead of sliding.
// ---------------------------------------------------------------------------
struct HLV_N {
    float n;
    float nA;
    float nB;
    float ridge;
    float3 w;
};

HLV_N HLV_Turb(float3 np, float flow, float warpAmt, int lod) {
    HLV_N o;
    float3 p0 = np + float3(0.0, flow, 0.0);
    float4 A = N34(p0);
    o.nA = A.w;
    o.nB = A.w;
    if (lod < 0) {
        o.n = A.w;
        o.ridge = 1.0 - abs(2.0 * A.w - 1.0);
        o.w = (A.xyz - 0.5) * 1.25;
        return o;
    }
    float3 p1 = p0 * 2.07 + (A.xyz - 0.5) * warpAmt + float3(4.7, 1.9 + flow * 0.37, 8.3);
    float4 B = N34(p1);
    o.nB = B.w;
    o.ridge = 1.0 - abs(2.0 * B.w - 1.0);
    o.w = (A.xyz - 0.5) + 0.42 * (B.xyz - 0.5);
    if (lod == 0) {
        o.n = 0.64 * A.w + 0.36 * B.w;
        return o;
    }
    float3 p2 = p1 * 2.11 + (B.xyz - 0.5) * (warpAmt * 0.8) + float3(9.1, 2.3 + flow * 0.22, 5.7);
    float4 C = N34(p2);
    if (lod == 1) {
        o.n = 0.55 * A.w + 0.30 * B.w + 0.15 * C.w;
        return o;
    }
    float3 p3 = p2 * 2.03 + (C.xyz - 0.5) * (warpAmt * 0.6) + float3(2.9, 6.1 + flow * 0.15, 11.3);
    float4 D = N34(p3);
    o.n = 0.46 * A.w + 0.27 * B.w + 0.17 * C.w + 0.10 * D.w;
    return o;
}

// ---------------------------------------------------------------------------
// Density / temperature fields. Every sampler returns:
//   x = extinction coefficient (1/m, already scaled by opacity strength)
//   y = temperature 0..1 (fire kinds)
//   z = soot fraction 0..1 (fire kinds)
//   w = kind special (pool: amber film weight, fireball: inner soot glow)
// All fields fit inside their ctx proxy and vanish before its boundary.
// ---------------------------------------------------------------------------

// The volume axis limits the ray interval, but never rotates the texture.
// Bend the centerline gradually above a rounded, irregular contact region.
Texture3D<float4> HLFlow : register(t120);
float4 HLV_Attached(HLV_Ctx c,float3 p,int lod,bool engine){
    float3 rel=p-c.o;
    float h=dot(rel,c.ax);
    float y=h/c.H;
    float lift=smoothstep(0.0,0.65,y);
    float3 lateral=(rel-c.ax*h)/c.R;
    float3 offset=float3(c.seed*17.0,c.seed*6.7,c.seed*27.2);
    float3 field=lerp(rel,rel-c.ax*max(0.0,h)+float3(0,max(h,0.0),0),lift);
    float3 np=field/float3(c.R*.76,c.H*.38,c.R*.76)+offset;
    float4 flow=0;
#if HL_FIRE_DETAIL > 0
    float2 uv=saturate(.5+field.xz/c.R*.30+.17*(frac(offset.xz)-.5));
    float fy=clamp(.065+max(y,0)*.81,.056,.975);
    flow=HLFlow.SampleLevel(Rep,float3(.025+.95*uv.x,fy,.025+.95*uv.y),0);
#endif
    float heat=flow.w;
    float3 npWarp=float3(flow.x,flow.y*.26,flow.z)*(.12+.26*lift);
    HLV_N nz=HLV_Turb(np-npWarp,-c.tm*(engine?1.98:1.67),1.05,lod);
    float ripple=nz.n-.5;
    float fold=nz.ridge-.5;
    float3 warp=nz.w*(.085+.43*lift)+npWarp;
    float r=length(lateral+warp-c.ax*dot(warp,c.ax));
    // The lower envelope is a noisy ellipsoid, never a planar cutoff.
    float3 root=rel/c.R;
    float rootDist=length(root*float3(1,1.34,1)+.14*nz.w);
    float contact=1.0-smoothstep(.37,.99,rootDist-.32*ripple-.12*fold);
    float under=1.0-smoothstep(.05,.70,-h/c.R+.36*ripple);
    float bed=saturate(contact+under*(1.0-smoothstep(.12,.38,y)));
    float tongue=.72+.48*ripple+.23*fold+.54*heat;
    float taper=1.0-smoothstep(.04,1.06,y);
    float width=(engine?.60:.68)*taper+.11+.16*bed;
    float edge=width-r+.48*ripple+.22*fold+.38*heat;
    float envelope=smoothstep(-.075,.18,edge)*smoothstep(-.10,.14,tongue-y);
    float upper=smoothstep(-.18,.38,h/c.R+.36*ripple+.28*fold)*under*(1.0-smoothstep(1.0,1.17,y));
    float body=max(contact*.92,envelope*upper);
    float fray=saturate(.58+1.15*ripple+.57*fold+.85*heat);
    float density=body*lerp(.96,.27+fray,lift);
    float soot=smoothstep(.34,.95,y+.20*fold-.34*heat);
    float temp=.65+.13*bed+.40*ripple+.15*fold+.26*heat-.43*max(y,0)-.26*soot;
    temp-=.18*(1.0-smoothstep(.0,.44,body));
    return float4(c.k0*c.strength*density,saturate(temp),soot,0);
}

// Kind 12: tall irregular crown fire. The crown is eroded into separate
// clumps by low-frequency holes, with unburned dark soot gaps between bright
// tongues, a slender trunk flame and ragged tips.
float4 HLV_Tree(HLV_Ctx c, float3 p, int lod) {
    float3 rel = p - c.o;
    float h = dot(rel, c.ax);
    float2 q2 = float2(dot(rel, c.e1), dot(rel, c.e2));
    float y = h / c.H;
    float cy = saturate((y - 0.10) / 0.90);
    float f = 1.0 / clamp(0.34 * c.H, 0.22, max(0.70 * c.R, 0.30));
    float3 sw = float3(sin(c.tm * 0.29 + c.seed * 31.0), 0.0, cos(c.tm * 0.34 + c.seed * 19.0)) * 0.6;
    float3 np = float3(q2.x * f, h * f * 0.85, q2.y * f) + float3(c.seed * 13.7, c.seed * 29.3, c.seed * 7.1) + sw;
    HLV_N nz = HLV_Turb(np, -c.tm * c.rate, 1.65, lod);

    float warpAmp = 0.30 + 0.32 * cy;
    float2 qn = q2 / c.R + float2(nz.w.x, nz.w.z) * warpAmp;
    float rn = length(qn);
    float band = 2.0 * cy - 1.0;
    float prof = 0.76 * (0.20 + 0.85 * sqrt(saturate(1.0 - band * band)));
    float rim = 1.0 - smoothstep(prof * 1.02 + 0.06, prof * 1.32 + 0.12, rn);
    float crownY = smoothstep(0.07, 0.20, y);
    float lift = smoothstep(0.10, 0.95, cy);
    float S = (prof - rn) * 1.75
            + (nz.n - 0.5) * (2.9 + 0.5 * lift)
            + (nz.ridge - 0.5) * 0.95;
    float body = smoothstep(-0.04, 0.22, S) * rim * crownY;
    float holeN = nz.nA * 0.55 + nz.nB * 0.45 + (nz.ridge - 0.5) * 0.20;
    float holes = smoothstep(0.34, 0.56, holeN);
    body *= lerp(0.16, 1.0, holes);

    float rt = c.R * 0.15 + min(0.06, c.R * 0.55);
    float2 tp = q2 + float2(nz.w.x, nz.w.z) * (0.35 * rt);
    float rq = length(tp) / rt;
    float trunkS = (1.0 - rq) * 1.5 + (nz.n - 0.5) * 2.1 + (nz.ridge - 0.5) * 0.6;
    float trunk = smoothstep(0.0, 0.30, trunkS) * (1.0 - smoothstep(0.18, 0.42, y))
                * smoothstep(-0.015, 0.02, y) * smoothstep(1.35, 1.0, rq);
    float topT = smoothstep(0.74, 0.92, y) * (1.0 - smoothstep(1.00, 1.09, y))
               * smoothstep(0.0, 0.45, (0.38 - rn) + (nz.n - 0.5) * 1.35 + (nz.ridge - 0.4) * 0.4);
    float crown = 0.80 + 0.45 * saturate(c.aux);
    float dens = body * crown + 0.70 * trunk + topT * (0.45 + 0.45 * nz.n);
    float baseCut = smoothstep(-0.02, 0.015, y) * (1.0 - smoothstep(1.055, 1.10, y));
    float sigma = c.k0 * baseCut * dens * c.strength;

    float burn = smoothstep(0.30, 0.72, nz.n * 0.62 + nz.ridge * 0.38 + 0.16 * (1.0 - cy) - 0.06);
    float temp = (0.80 - 0.46 * y + 0.34 * (nz.n - 0.5) + 0.20 * (nz.ridge - 0.5)) * (0.30 + 0.88 * burn);
    temp *= 1.0 - 0.55 * smoothstep(0.0, 0.45, topT);
    float soot = saturate(1.0 - burn * 1.25 + 0.35 * (1.0 - holes) + 0.25 * smoothstep(0.60, 0.95, y));
    return float4(sigma, saturate(temp), soot, 0.0);
}

// Kind 9: wind-leaned ground-hugging pool fire. A thin film of flame covers
// the pool, taller tongues stand on the upwind side, the column bends with
// the wind, and an amber reaction zone sits on the fuel film.
float4 HLV_Pool(HLV_Ctx c, float3 p, int lod) {
    float3 rel = p - c.o;
    float gy = rel.y;
    float Y = gy / c.H;
    float Yc = saturate(Y);
    float2 w2 = float2(c.wind.x, c.wind.z);
    float shear = 0.62 * c.lean * gy * (0.5 + 0.5 * Yc);
    float2 h2 = rel.xz - w2 * shear;
    float rp = length(h2) / c.R;
    float cell = clamp(0.52 * c.H, 0.16, max(0.45 * c.R, 0.20));
    float f = 1.0 / cell;
        float3 sw = float3(0,0,0);
    float3 np = float3(h2.x * f, gy * f * 0.78, h2.y * f) + float3(c.seed * 11.7, c.seed * 5.1, c.seed * 27.3) + sw;
    HLV_N nz = HLV_Turb(np, -c.tm * c.rate, 1.50, lod);

    float warpAmp = 0.05 + 0.31 * Yc;
    float2 qn = h2 / c.R + float2(nz.w.x, nz.w.z) * warpAmp;
    float rq = length(qn);
    // Break up the perimeter without translating the fuel bed.
    float tongues = nz.ridge - 0.5;
#if HL_FIRE_DETAIL > 0
    float2 fuelUV = saturate(.5+.32*h2/c.R);
    float fuelHeat=HLFlow.SampleLevel(Rep,float3(fuelUV.x,.06+.82*Yc,fuelUV.y),0).w;
    tongues += .55*fuelHeat;
#endif
    float rim = 1.0 - smoothstep(0.80, 1.15, rq - 0.23 * tongues);
    float uw0 = -dot(rel.xz / c.R, w2);
    float windTall = 0.55 * min(c.lean, 1.6) * saturate(uw0);
    float envY = (0.68 + 0.32 * tongues) * (1.0 + windTall) * (1.0 - 0.52 * smoothstep(0.25, 1.0, rp));
    float film = rim * exp(-max(Y, 0.0) * 5.0);
    float S = (envY - Y) * 1.60
            + (nz.n - 0.5) * (1.85 + 0.85 * Yc)
            + (nz.ridge - 0.52) * 0.50
            + 0.42 * film;
    float baseCut = smoothstep(-0.02, 0.02, Y) * (1.0 - smoothstep(1.42, 1.62, Y));
    float body = smoothstep(0.0, 0.20, S) * rim;
    float sheet = rim * exp(-max(Y, 0.0) * 7.0);
    float filmHeat = sheet * smoothstep(0.03, 0.20, S) * (1.0 - 0.55 * smoothstep(0.45, 0.85, nz.n));
    float sootM = smoothstep(0.18, 0.72, S) * smoothstep(0.28, 0.85, Y) + 0.35 * smoothstep(0.70, 1.05, Y) * body;
    float dens = body * (0.62 + 0.34 * sheet + 0.25 * nz.ridge) + 0.55 * sheet * smoothstep(0.0, 0.12, S);
    float sigma = c.k0 * baseCut * dens * c.strength;

    float temp = 0.76 - 0.47 * Y + 0.38 * (nz.n - 0.5) + 0.18 * (nz.ridge - 0.5)
               + 0.14 * sheet - 0.36 * sootM - 0.22 * (1.0 - smoothstep(0.0, 0.24, S));
    return float4(sigma, saturate(temp), saturate(sootM), saturate(filmHeat));
}

// Kind 11: small burning debris. A dark charred lump with glowing cracks emits
// a high-radiance flame tail along the axis that tears into a sooty wisp.
float4 HLV_Debris(HLV_Ctx c, float3 p, int lod) {
    float3 rel = p - c.o;
    float sAx = dot(rel, c.ax);
    float u = dot(rel, c.e1);
    float v = dot(rel, c.e2);
    float s = sAx / c.H;
    float heatM = saturate(c.aux);
    float f = 1.0 / clamp(c.R * 1.15, 0.06, 0.55);
        float3 sw = float3(0,0,0);
    float3 np = float3(u * f, sAx * f * 0.72, v * f) + float3(c.seed * 23.1, c.seed * 9.7, c.seed * 15.3) + sw;
    HLV_N nz = HLV_Turb(np, -c.tm * c.rate, 1.35, lod);

    float rl = length(rel) / c.R;
    float lumpS = (1.0 - rl) * 1.70 + (nz.n - 0.5) * 0.85;
    float lumpBody = smoothstep(0.0, 0.24, lumpS) * (1.0 - smoothstep(0.92, 1.12, rl));
    float hotCrack = smoothstep(0.40, 0.74, nz.nA * 0.60 + nz.ridge * 0.40 + 0.16 * (1.0 - rl));
    float tLump = saturate((0.46 + 0.54 * hotCrack + 0.20 * (1.0 - saturate(rl)) + 0.14 * (nz.n - 0.5)) * lerp(0.72, 1.10, heatM));

    float tailMask = smoothstep(0.0, 0.10, s) * (1.0 - smoothstep(0.84, 1.02, s));
    float rt = 1.25 - 0.55 * saturate(s);
    float2 qraw = float2(u, v) / c.R + float2(nz.w.x, nz.w.z) * (0.22 + 0.55 * saturate(s));
    float qlen = length(qraw);
    float rq = qlen / max(rt, 0.20);
    float tailRim = 1.0 - smoothstep(rt * 0.92, rt * 1.38, qlen);
    float tailS = (1.0 - rq) * 1.35 + (nz.n - 0.5) * (1.9 + 0.8 * saturate(s)) + (nz.ridge - 0.5) * 0.55 + (0.86 - s) * 0.95;
    float tailBody = smoothstep(0.0, 0.22, tailS) * tailMask * tailRim;

    float wLump = lumpBody * 1.45;
    float wTail = tailBody * (0.60 + 0.45 * nz.ridge);
    float sigma = c.k0 * (wLump + wTail) * c.strength;
    float tTail = 0.84 - 0.62 * s + 0.40 * (nz.n - 0.5) + 0.18 * (nz.ridge - 0.5)
                - 0.25 * (1.0 - smoothstep(0.0, 0.25, tailS));
    tTail *= 1.0 - 0.65 * smoothstep(0.72, 0.98, s);
    float wsum = max(wLump + wTail, 1e-4);
    float temp = (tLump * wLump + tTail * wTail) / wsum;
    float sootLump = 1.0 - hotCrack * 1.1;
    float sootTail = saturate(smoothstep(0.66, 0.96, s) + 0.35 * (1.0 - smoothstep(0.0, 0.30, tailS)));
    float soot = (sootLump * wLump + sootTail * wTail) / wsum;
    return float4(sigma, saturate(temp), saturate(soot), 0.0);
}

// Kind 8: blast fireball. Ignition flash -> lobed rolling fireball -> cooling
// soot shell -> dark smoke. t = age / aux (aux = fireball stage duration).
float4 HLV_Fireball(HLV_Ctx c, float3 p, int lod) {
    float3 rel = p - c.o;
    float lat1 = dot(rel, c.e1) / max(c.rs, 1e-4);
    float lat2 = dot(rel, c.e2) / max(c.rs, 1e-4);
    float an = dot(rel, c.ax) / max(c.ra, 1e-4);
    float eRaw = sqrt(lat1 * lat1 + lat2 * lat2 + an * an);
    float edge = 1.0 - smoothstep(0.84, 1.0, eRaw);
    float t = c.age / max(c.aux, 0.05);
    float tc = clamp(t, 0.0, 2.5);
    float f = 1.0 / max(c.rs * 0.60, 0.07);
        float3 sw = float3(0,0,0);
    float3 np = float3(dot(rel, c.e1), dot(rel, c.ax), dot(rel, c.e2)) * f
              + float3(c.seed * 17.3, c.seed * 31.1, c.seed * 7.9) + sw;
    HLV_N nz = HLV_Turb(np, -c.tm * c.rate, 1.85, lod);

    float2 lw = float2(lat1, lat2) + float2(nz.w.x, nz.w.z) * 0.72;
    float aw = an + nz.w.y * 0.30;
    float e = sqrt(dot(lw, lw) + aw * aw);
    float S = (1.0 - e) * 1.55 + (nz.n - 0.5) * 1.75 + (nz.ridge - 0.5) * 0.45;
    float flash = 1.0 - smoothstep(0.0, 0.20, t);
    float cool = smoothstep(0.51, 1.13, t);
    float sootShell = smoothstep(0.08, 0.55, t);
    float shellBand = smoothstep(0.48, 0.88, eRaw) * sootShell;
    float disp = 1.0 / (1.0 + 0.55 * max(tc - 1.05, 0.0));
    float body = smoothstep(0.0, 0.20, S) * edge;
    float dens = body * (0.72 + 0.40 * nz.ridge + 0.55 * sootShell * shellBand) * disp;
    float sigma = c.k0 * dens * c.strength;

    float cracks = smoothstep(0.42, 0.82, nz.n) * (1.0 - 0.50 * shellBand);
    float core = 1.0 - smoothstep(0.0, 0.72, eRaw);
    float burn = saturate((1.0 - cool) * (0.72 + 0.52 * cracks + 0.36 * core + 0.50 * flash)
                        + 0.35 * flash - 0.30 * shellBand * (1.0 - flash));
    float temp = saturate(burn * (0.86 + 0.24 * (nz.n - 0.5) + 0.22 * cracks + 0.22 * flash)
                        + 0.40 * flash * saturate(1.05 - eRaw));
    float inner = saturate((1.0 - 0.80 * cool) * (0.30 + 0.70 * cracks) * smoothstep(0.0, 0.22, S) * edge);
    return float4(sigma, temp, saturate(1.0 - burn * 1.05), inner);
}

// Kind 13: long-lived dispersing smoke volume. Density thins and softens with
// normalised age (aux): mixing length grows, turbulence amplitude and peak
// extinction fall, edges feather - dispersion is in the density field itself.
float4 HLV_Smoke(HLV_Ctx c, float3 p, int lod) {
    // Ground fuel uses 2 + normalized age. Preserve the same smoke motion.
    float ageN = max(c.aux >= 2.0 ? c.aux - 2.0 : c.aux, 0.0);
    float ageC = saturate(ageN);
    float3 rel = p - c.o;
    float lat1 = dot(rel, c.e1) / max(c.rs, 1e-4);
    float lat2 = dot(rel, c.e2) / max(c.rs, 1e-4);
    float an = dot(rel, c.ax) / max(c.ra, 1e-4);
    float eRaw = sqrt(lat1 * lat1 + lat2 * lat2 + an * an);
    float edge = 1.0 - smoothstep(0.82, 1.0, eRaw);
    float grow = 1.0 + 0.25 * ageN;
    float f = 1.0 / max(c.rs * 0.72 * grow, 0.08);
    float3 sw = float3(sin(c.tm * 0.21 + c.seed * 27.0), 0.0, cos(c.tm * 0.19 + c.seed * 11.0)) * 0.55;
    float3 np = float3(dot(rel, c.e1), dot(rel, c.ax), dot(rel, c.e2)) * f
              + float3(c.seed * 15.3, c.seed * 37.1, c.seed * 9.7) + sw;
    HLV_N nz = HLV_Turb(np, -c.tm * c.rate, 1.55, lod);

    float turbAmp = lerp(2.00, 1.10, ageC);
    float warpAmp = 0.42 * lerp(1.10, 0.80, ageC);
    float2 lw = float2(lat1, lat2) + float2(nz.w.x, nz.w.z) * warpAmp;
    float aw = an + nz.w.y * 0.26;
    float e = sqrt(dot(lw, lw) + aw * aw);
    float soft = lerp(0.10, 0.30, ageC);
    float S = (1.0 - e) * 1.35 + (nz.n - 0.5) * turbAmp + (nz.ridge - 0.5) * 0.55;
    float shape = smoothstep(-soft, 0.42 + 0.20 * soft, S);
    float disp = 1.0 / (1.0 + 0.85 * ageN + 0.22 * ageN * ageN);
    float dens = shape * (0.64 + 0.48 * nz.ridge) * edge * lerp(0.94, 0.74, ageC) * disp;
    float sigma = c.k0 * dens * c.strength;
    return float4(sigma, 0.0, 1.0, 0.0);
}

float4 HLV_SampleFire(HLV_Ctx c, float3 p, int lod) {
    [branch] if (c.kind == 7) return HLV_Attached(c, p, lod, false);
    if (c.kind == 8) return HLV_Fireball(c, p, lod);
    if (c.kind == 9) return HLV_Pool(c, p, lod);
    if (c.kind == 10) return HLV_Attached(c, p, lod, true);
    if (c.kind == 11) return HLV_Debris(c, p, lod);
    if (c.kind == 12) return HLV_Tree(c, p, lod);
    return float4(0.0, 0.0, 1.0, 0.0);
}

float4 HLV_SampleSmoke(HLV_Ctx c, float3 p, int lod) {
    return HLV_Smoke(c, p, lod);
}

float3 HLV_FireLights(float3 p) {
    float3 acc = float3(0.0, 0.0, 0.0);
    int nl = (int)Misc.x;
    [loop] for (int k = 0; k < LMAX; k++) {
        if (k >= nl) break;
        if (LD[k].w < -1.5) {
            float rng = max(LP[k].w, 0.01);
            float3 dl = LP[k].xyz - p;
            float l2 = dot(dl, dl);
            float win = saturate(1.0 - sqrt(l2) / rng);
            float att = (win * win) / (1.0 + l2 * min(0.004, 14.0 / (rng * rng)));
            acc += LC[k].rgb * att;
        }
    }
    return acc;
}

// Genuine volumetric self-shadowing: short light march through the same density
// field (coarse LOD) toward the light, bounded by the proxy exit distance.
#if HL_SHADOW_STEPS > 0
#define HLV_SHADOW_BOUND HL_SHADOW_STEPS
#else
#define HLV_SHADOW_BOUND 1
#endif

float HLV_FireSunShadow(HLV_Ctx c, float3 p, float3 ldir, int taps) {
    float sExit = HLV_ExitDist(c, p, ldir);
    if (sExit <= 1e-3 || taps <= 0) return 1.0;
    float sd = sExit / (float)max(taps, 1);
    float tau = 0.0;
    [loop] for (int j = 0; j < HLV_SHADOW_BOUND; j++) {
        if (j >= taps) break;
        float3 sp = p + ldir * (sd * ((float)j + 0.5));
        tau += HLV_SampleFire(c, sp, -1).x * sd;
    }
    return exp(-tau * 0.85);
}

float HLV_SmokeShadow(HLV_Ctx c, float3 p, float3 ldir, int taps) {
    float sExit = HLV_ExitDist(c, p, ldir);
    if (sExit <= 1e-3 || taps <= 0) return 1.0;
    float sd = sExit / (float)max(taps, 1);
    float tau = 0.0;
    [loop] for (int j = 0; j < HLV_SHADOW_BOUND; j++) {
        if (j >= taps) break;
        float3 sp = p + ldir * (sd * ((float)j + 0.5));
        tau += HLV_SampleSmoke(c, sp, -1).x * sd;
    }
    return exp(-tau);
}

// ---------------------------------------------------------------------------
// Vertex stage: stock VPuff output for kinds 0..6, tight camera-facing proxy
// for kinds 7..13. When the eye is inside the proxy (or its bounding sphere)
// a camera-forward full-view quad is emitted so rays that start inside or
// pass the centre plane are never lost.
// ---------------------------------------------------------------------------
PP HLVolumeVS(VP_ instance, out nointerpolation float3 origin : TEXCOORD4) {
    origin = instance.a.xyz;
    PP o = VPuff(instance);
    float kindF = floor(instance.b.w);
    [branch] if (kindF >= 7.0) {
        int kind = (int)kindF;
        if (kind <= 13) {
            float seed = frac(instance.b.w);
            // Keep the CPU engine identity and dimensions. Share the working plume
            // proxy and pixel path to avoid clipping on the engine variant.
            if (kind == 10) {
                kind = 7;
                o.b.w = 7.0 + seed;
                o.b.x = instance.b.x * 1.16;
            }
            HLV_Ctx c = HLV_MakeCtx(kind, instance.a.xyz, instance.c.xyz, instance.a.w, instance.b.z,
                                    instance.b.x, instance.b.y, instance.c.w, seed);
            float3 cs = HLV_SupportCenter(c);
            float3 E = Cam.xyz;
            float3 toC = cs - E;
            float D = length(toC);
            float Rb = max(HLV_BoundRadius(c), 0.05);
            bool inside = HLV_CamInside(c, E) || (D < Rb * 1.15);
            float3 r, u;
            float3 Cb;
            float sx, sy;
            [branch] if (inside) {
                float4 fp = mul(float4(0.0, 0.0, 1.0, 1.0), IVP);
                float fw = abs(fp.w) > 1e-6 ? fp.w : 1.0;
                float3 fwd = HLV_Nrm(fp.xyz / fw - E, toC / max(D, 1e-4));
                r = HLV_Nrm(cross(fwd, float3(0.0, 1.0, 0.001)), float3(1.0, 0.0, 0.0));
                u = cross(r, fwd);
                float Dp = clamp(0.15 * Rb, 0.40, 3.0);
                Cb = E + fwd * Dp;
                sx = 4.0 * Dp;
                sy = 4.0 * Dp;
            } else {
                float3 f = toC / max(D, 1e-4);
                r = HLV_Nrm(cross(f, float3(0.0, 1.0, 0.001)), float3(1.0, 0.0, 0.0));
                u = cross(r, f);
                sx = HLV_SupportHalf(c, r);
                sy = HLV_SupportHalf(c, u);
                float scale;
                if (D > Rb * 1.02) scale = min(D / sqrt(max(D * D - Rb * Rb, 0.002 * D * D)), 8.0);
                else scale = clamp(2.4 * Rb / max(D, 1e-3), 1.5, 10.0);
                Cb = cs;
                sx *= scale;
                sy *= scale;
            }
            float kx = o.t.x;
            float ky = o.t.y;
            float3 wpos = Cb + r * (sx * kx) + u * (sy * ky);
            o.w = wpos;
            o.t = float2(kx, ky);
            o.pos = mul(float4(wpos, 1.0), VP);
        }
    }
    return o;
}

// ---------------------------------------------------------------------------
// Pixel stage.
// ---------------------------------------------------------------------------
float4 HLVolumePS(PP i, nointerpolation float3 origin : TEXCOORD4) : SV_Target {
    int kind = (int)floor(i.b.w);
    [branch] if (kind < 7 || kind > 13) return PPuff(i);

    float seed = frac(i.b.w);
    float Rraw = max(i.g.z, 0.01);
    float Lraw = max(i.b.z, 0.01);
    float age = max(i.b.x, 0.0);
    float strength = saturate(i.b.y);
    float aux = i.c.w;
    HLV_Ctx ctx = HLV_MakeCtx(kind, origin, i.c.xyz, Rraw, Lraw, age, strength, aux, seed);

    float3 eye = Cam.xyz;
    float3 toFrag = i.w - eye;
    float vlen = length(toFrag);
    float3 rd = toFrag / max(vlen, 1e-4);
    float2 px = i.pos.xy;

    int2 ipx = (int2)(px * Ext.w);
    ipx = clamp(ipx, int2(0, 0), (int2)max(Scr.xy - 1.0, 1.0));
    float t0, t1;
    if (!HLV_RayClip(ctx, eye, rd, t0, t1)) discard;
    float surf = Dist(ipx);
    if (t1 <= 0.05) discard;
    t0 = max(t0, 0.05);
    t1 = min(t1, surf);
    if (t1 <= t0 + 1e-4) discard;

    float3 sc = HLV_SupportCenter(ctx);
    float dc = length(sc - eye);
    float Rb = max(HLV_BoundRadius(ctx), 0.05);
    float projected = Rb * Scr.y / max(dc, 0.10);

    [branch] if (kind == 13) {
        // ================================================================ SMOKE
        float eyeFade = smoothstep(0.03, 0.65, dc / max(ctx.fadeR, 0.06));
        if (eyeFade < 0.003) discard;

        int steps = HL_STEPS;
        if (projected < 6.0) steps = max(2, HL_STEPS / 3);
        else if (projected < 18.0) steps = max(3, (HL_STEPS * 2) / 3);
        int lodS = HL_SMOKE_DETAIL;

        int nl = (int)Misc.x;
        float3 sunDir = HLV_Nrm(SunD.xyz, float3(0.0, 1.0, 0.0));
        float3 keyPos = float3(0.0, 0.0, 0.0);
        int keyIdx = -1;
        float keyScore = 0.0;
        [loop] for (int k = 0; k < LMAX; k++) {
            if (k >= nl) break;
            if (LD[k].w < -1.5) {
                float rng = max(LP[k].w, 0.01);
                float3 dl = LP[k].xyz - ctx.o;
                float l2 = dot(dl, dl);
                float win = saturate(1.0 - sqrt(l2) / rng);
                float att = (win * win) / (1.0 + l2 * min(0.004, 14.0 / (rng * rng)));
                float sc2 = dot(LC[k].rgb, float3(0.3, 0.6, 0.1)) * att;
                if (sc2 > keyScore) {
                    keyScore = sc2;
                    keyPos = LP[k].xyz;
                    keyIdx = k;
                }
            }
        }
        float sunLum = dot(SunC.rgb, float3(0.3, 0.6, 0.1));
        bool sunWeak = (sunLum * saturate(SunD.y * 3.0 + 0.25)) < 0.02;
        bool hasKey = keyScore > 1e-4;
        int sunTaps = sunWeak ? 0 : HL_SHADOW_STEPS;
        int keyTaps = 0;
        if (hasKey) {
            if (HL_SHADOW_STEPS >= 2) keyTaps = HL_SHADOW_STEPS;
            else if (sunWeak) keyTaps = HL_SHADOW_STEPS;
        }
        if (projected < 8.0) {
            sunTaps = min(sunTaps, 1);
            keyTaps = min(keyTaps, 1);
        }

        float stepLen = (t1 - t0) / (float)max(steps, 1);
        float jit = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715)) + seed * 3.17));
        float tStart = t0 + stepLen * jit;
        float softDepth = max(stepLen * 1.5, 0.03 * min(ctx.rs, ctx.fadeR));
        bool fuelSmoke = aux >= 2.0;
        float ageN = saturate(fuelSmoke ? aux - 2.0 : aux);
        float3 alb = lerp(float3(0.36, 0.35, 0.34), float3(0.55, 0.55, 0.56), ageN);
        float trans = 1.0;
        float3 sum = float3(0.0, 0.0, 0.0);

        [loop] for (int s = 0; s < HL_STEPS; s++) {
            if (s >= steps) break;
            float t = tStart + stepLen * (float)s;
            float3 p = eye + rd * t;
            float4 f = HLV_SampleSmoke(ctx, p, lodS);
            float sigma = f.x;
            if (sigma > 1e-4) {
                float depthFade = 1.0;
                if (surf < 1e8) depthFade = smoothstep(0.0, softDepth, surf - t);
                float ext = sigma * eyeFade * depthFade * stepLen;
                if (ext > 1e-5) {
                    float Ts = 1.0;
                    float Tk = 1.0;
                    if (sunTaps > 0) Ts = HLV_SmokeShadow(ctx, p, sunDir, sunTaps);
                    if (keyTaps > 0) {
                        float3 kd = HLV_Nrm(keyPos - p, float3(0.0, 1.0, 0.0));
                        Tk = HLV_SmokeShadow(ctx, p, kd, keyTaps);
                    }
                    // Henyey-Greenstein forward + mild back lobe, normalised to isotropic=1
                    float cosS = clamp(dot(rd, sunDir), -1.0, 1.0);
                    float phaseN = 0.56 * HLV_HG(cosS, 0.58) + 0.29 * HLV_HG(cosS, -0.22) + 0.15;
                    float TsSoft = sqrt(max(Ts, 1e-4));
                    float3 Lsun = SunC.rgb * (phaseN * Ts + 0.20 * TsSoft);

                    float3 relU = HLV_Nrm(p - ctx.o, ctx.ax);
                    float skyMix = saturate(0.5 + 0.5 * relU.y);
                    float ambOcc = 0.48 + 0.52 * saturate(TsSoft);
                    float3 amb = lerp(AmbD.rgb, AmbU.rgb, skyMix) + Scr.z * 0.40;
                    float3 Lamb = amb * (ambOcc * 1.05);

                    float3 Lfire = float3(0.0, 0.0, 0.0);
                    [loop] for (int lk = 0; lk < LMAX; lk++) {
                        if (lk >= nl) break;
                        if (LD[lk].w >= -1.5) continue;
                        float rng = max(LP[lk].w, 0.01);
                        float3 dl = LP[lk].xyz - p;
                        float l2 = dot(dl, dl);
                        float l = sqrt(max(l2, 1e-6));
                        float win = saturate(1.0 - l / rng);
                        float att = (win * win) / (1.0 + l2 * min(0.004, 14.0 / (rng * rng)));
                        float cosL = clamp(dot(rd, dl / l), -1.0, 1.0);
                        float ph = 0.70 + 0.30 * HLV_HG(cosL, 0.40);
                        float shad = 1.0;
                        if (lk == keyIdx && hasKey) shad = Tk + 0.22 * pow(max(Tk, 1e-4), 0.45);
                        Lfire += LC[lk].rgb * (att * ph * shad);
                    }

                    if (fuelSmoke) alb = lerp(float3(0.052,0.043,0.034),float3(0.135,0.113,0.093),ageN);
                    float3 L = alb * (Lsun + Lamb + Lfire) + float3(0.010, 0.010, 0.012) * (0.4 + 0.6 * ambOcc);
                    float a = 1.0 - exp(-ext);
                    sum += trans * a * L;
                    trans *= 1.0 - a;
                    if (trans < 0.02) break;
                }
            }
        }
        float alpha = 1.0 - trans;
        if (alpha < 0.002 && dot(sum, 1.0) < 0.002) discard;
        float hzT = 1.0 - Haze(rd, 0.5 * (t0 + t1));
        float3 sky = SkyBase(Nrm(float3(rd.x, max(rd.y, 0.0) + 0.015, rd.z)));
        float3 outc = lerp(sky * alpha, sum, hzT);
        if (Bad(outc)) outc = sky * alpha;
        return float4(outc, alpha);
    }

    // ================================================================ FIRE 7..12
    float eyeFade = smoothstep(0.04, 0.88, dc / max(ctx.fadeR, 0.06));
    if (eyeFade < 0.003) discard;

    int steps = HL_STEPS;
    if (projected < 6.0) steps = max(2, HL_STEPS / 3);
    else if (projected < 18.0) steps = max(3, (HL_STEPS * 2) / 3);
    if (kind == 11) steps = min(steps, 6);
    if (kind == 9) steps = min(steps, max(4, (HL_STEPS * 3) / 4));

    int lod = HL_FIRE_DETAIL;
    if (HL_FIRE_DETAIL > 0 && projected > 90.0) lod = 2;

    int shTaps = HL_SHADOW_STEPS;
    if (kind == 11) shTaps = min(shTaps, 1);
    if (kind == 9) shTaps = min(shTaps, 2);
    if (projected < 8.0) shTaps = min(shTaps, 1);

    float stepLen = (t1 - t0) / (float)max(steps, 1);
    float jit = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715)) + seed * 3.17));
    float tStart = t0 + stepLen * (kind == 8 ? jit : 0.43 + 0.14 * jit);
    float softDepth = max(stepLen * 1.5, 0.03 * min(ctx.rs, ctx.fadeR));
    float3 sunDir = HLV_Nrm(SunD.xyz, float3(0.0, 1.0, 0.0));
    int style = clamp((int)Ext.x, 0, 3);
    float invExp = 1.0 / max(AmbU.w, 0.05);
    float3 ambCol = lerp(AmbD.rgb, AmbU.rgb, 0.62) + Scr.z * 0.35;
    float3 sootAlbedo = float3(0.045, 0.039, 0.035);
    float t8 = kind == 8 ? saturate(age / max(aux, 0.05)) : 0.0;
    float flash8 = kind == 8 ? (1.0 - smoothstep(0.02, 0.24, t8)) : 0.0;
    float heatM = saturate(aux);

    float trans = 1.0;
    float3 sum = float3(0.0, 0.0, 0.0);
    [loop] for (int s = 0; s < HL_STEPS; s++) {
        if (s >= steps) break;
        float t = tStart + stepLen * (float)s;
        float3 p = eye + rd * t;
        float4 f = HLV_SampleFire(ctx, p, lod);
        float sigma = f.x;
        if (sigma > 1e-4) {
            float depthFade = 1.0;
            if (surf < 1e8) depthFade = smoothstep(0.0, softDepth, surf - t);
            float ext = sigma * eyeFade * depthFade * stepLen;
            if (ext > 1e-5) {
                float temp = saturate(f.y);
                float soot = saturate(f.z);
                float sunT = 1.0;
                if (shTaps > 0) sunT = HLV_FireSunShadow(ctx, p, sunDir, shTaps);
                float emis = smoothstep(0.03, 0.42, temp);

                float3 glow = Hot(temp, style) * (0.96 + 0.12 * temp);
                if (kind == 8) glow += float3(1.0, 0.82, 0.55) * (flash8 * 1.16 * invExp);
                else if (kind == 10) glow *= 1.0 + 0.20 * heatM;
                else if (kind == 11) glow *= 1.25 + 0.25 * heatM;

                float3 fireL = float3(0.0, 0.0, 0.0);
                if (soot > 0.04 && emis < 0.985) fireL = HLV_FireLights(p);
                float3 litSoot = sootAlbedo * (ambCol * (0.80 + 0.40 * sunT) + SunC.rgb * (sunT * 0.90) + fireL * 1.40);
                float3 radiance = lerp(litSoot, glow, emis);

                if (kind == 9) {
                    float bw = saturate(f.w * 1.15);
                    float3 amber = float3(1.42, 0.36, 0.026) * invExp * (0.70 + 0.40 * temp);
                    radiance = lerp(radiance, amber, bw * 0.86);
                } else if (kind == 8) {
                    radiance += float3(1.0, 0.27, 0.05) * (f.w * 0.42 * invExp) * (1.0 - emis);
                }

                float a = 1.0 - exp(-ext);
                sum += trans * a * radiance;
                trans *= 1.0 - a;
                if (trans < 0.015) break;
            }
        }
    }
    float alpha = 1.0 - trans;
    if (alpha < 0.002 && dot(sum, 1.0) < 0.002) discard;
    float hzT = 1.0 - Haze(rd, 0.5 * (t0 + t1));
    float3 sky = SkyBase(Nrm(float3(rd.x, max(rd.y, 0.0) + 0.015, rd.z)));
    float3 outc = lerp(sky * alpha, sum, hzT);
    if (Bad(outc)) outc = sky * alpha;
    return float4(outc, alpha);
}
