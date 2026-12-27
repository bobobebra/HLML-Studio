// HLML per-instance volume integration. Compiled against the installed game's shader interface.
PP HLVolumeVS(VP_ instance, out nointerpolation float3 origin : TEXCOORD4) {
    PP o = VPuff(instance);
    origin = instance.a.xyz;
    if (floor(instance.b.w)>=7) {
        float3 axis=instance.c.xyz;
        float3 mid=origin+.5*axis;
        float3 view=Nrm(mid-Cam.xyz);
        float3 side=cross(axis,view);
        if(dot(side,side)<1e-6) side=cross(float3(0,1,.001),view);
        side=Nrm(side);
        float3 vertical=cross(view,side);
        float width=max(instance.a.w,.01)*1.48;
        float height=max(length(axis)*.54,width*.75);
        float h=length(float2(dot(vertical,axis)*.54,width*dot(Nrm(axis),view)));
        o.w=mid+side*width*o.t.x+vertical*max(h,max(height*.55,width*.97))*o.t.y;
        o.pos=mul(float4(o.w,1),VP);
    }
    return o;
}

float3 HLStretch(float3 v,float3 axis,float scale) {
    return v+axis*(dot(v,axis)*(scale-1));
}

float4 HLVolumePS(PP i,nointerpolation float3 origin:TEXCOORD4):SV_Target {
    int typeID=(int)floor(i.b.w);
    bool plume=typeID==7;
    bool burst=typeID==8;
    // Kind 6 includes WoodFlames and uncovered native fires. They must
    // use both original shader stages, including the native card UVs.
    bool flame=plume||burst;
    float R=max(i.g.z,.01);
    float3 ray=i.w-Cam.xyz;
    float viewDist=max(length(ray),.001);
    ray/=viewDist;
    float projected=R*Scr.y/viewDist;
    [branch] if(!flame && (typeID!=0 || projected<1.6)) return PPuff(i);
    float seed=frac(i.b.w);
    float3 axis=flame?Nrm(i.c.xyz):float3(0,1,0);
    float3 mid=origin+(flame?.5*i.c.xyz:0);
    float width=burst?R:(flame?R*1.40:R);
    float height=flame?max(.52*length(i.c.xyz),width*.65):R;
    float3 rel=HLStretch(i.w-mid,axis,width/height)/width;
    float3 slope=HLStretch(ray,axis,width/height);
    float speed=max(length(slope),.001);
    slope/=speed;
    float offset=-dot(rel,slope);
    float3 closest=rel+offset*slope;
    float chord=1-dot(closest,closest);
    if(chord<=0)discard;
    // Clip the ray segment to the eye and the first opaque surface.
    float extent=sqrt(chord);
    float surface=Dist((int2)(i.pos.xy*Ext.w));
    float low=max(-extent,(.05-viewDist)*speed/width-offset);
    float high=min(extent,(surface-viewDist)*speed/width-offset);

    float fade=smoothstep(.10,flame?1.12:1.65,(viewDist-.35)/R)*saturate(i.b.y);
    if(fade<.003)discard;
    float haze=1-Haze(ray,viewDist);
    // Premultiplied additive light at the visible opaque hit, behind the flame.
    // Fade inside the proxy so no quad edge can show up on the fuselage.
    float3 spill=0;
    if((plume||burst)&&surface<1e7){
        float3 delta=Cam.xyz+ray*surface-mid;
        float reach=R*1.40;
        float att=saturate(1-dot(delta,delta)/(reach*reach));
        float pulse=burst?1.65*(1-smoothstep(.1,1.65,i.b.x)):.29+.016*sin(i.b.x*1.52+seed*31);
        float edge=1-smoothstep(.78,.99,max(abs(i.t.x),abs(i.t.y)));
        spill=float3(1,.275,.047)*att*att*pulse*fade*edge*haze;
    }
    if(high<=low){ if(spill.r<.001)discard; return float4(spill,0); }
    float3 sky=SkyBase(Nrm(float3(ray.x,max(ray.y,0)+.015,ray.z)));
    float3 baseCol=flame?float3(.058,.041,.035):max(i.c.rgb,.008);
    float heat=flame?1:saturate(i.b.z);
    float3 lighting=0;
    [branch] if(!flame){
      [loop] for(int j=0;j<(int)Misc.x;j++) if(LD[j].w < -1.5){
        float3 d=LP[j].xyz-mid;
        float radius=max(LP[j].w,.1);
        float att=saturate(1-length(d)/radius);
        lighting+=LC[j].rgb*(att*att*.26)/(1+dot(d,d)*min(.003,12/(radius*radius)));
      }
    }
    int steps=projected<7?4:(projected<26?HL_STEPS*2/3:HL_STEPS);
    if((plume||burst)&&projected>5)steps=HL_STEPS;
    float stepLen=(high-low)/steps;
    float jitter=frac(52.982*frac(dot(floor(i.pos.xy),float2(.06711056,.00583715))));
    float t=low+stepLen*(.46+.08*jitter);
    float transmission=1;
    float3 sum=0;
    float3 windOffset=float3(seed*37,seed*71-Cam.w*(flame?.86:.22+heat*.38),seed*13);
    float age=burst?i.b.x:0;
    float3 flow=seed*float3(23,47,19)-axis*age*.64;
    // Two slow, out-of-phase eddies. No scrolling vertical texture on
    // the whole flame. Only the crown responds strongly to moving noise.
    float phase=i.b.x*(.62+.14*seed)+seed*30;
    float2 roll=float2(sin(phase),cos(phase*.79+seed*14));
    float3 columnOffset=seed*float3(23,47,19)+float3(roll.x*.28,roll.y*.21,roll.y*.32);
    float3 bend=Nrm(cross(axis,abs(axis.x)<.8?float3(1,0,0):float3(0,0,1)));
    float3 tangent=cross(axis,bend);
    float facing=pow(saturate(dot(ray,SunD.xyz)),5);
    float3 sunLocal=Nrm(HLStretch(SunD.xyz,axis,width/height));
    [loop] for(int k=0;k<steps;k++,t+=stepLen){
        float3 p=closest+slope*t;
        float3 uv=p*(flame?1.95:1.55)+windOffset;
        if(plume){
            float h=dot(p,axis);
            float2 bed=float2(dot(p,bend),dot(p,tangent));
            uv=columnOffset+float3(bed.x*2.95,h*1.30,bed.y*2.95)
               +float3(roll.y*.36,-.32*roll.x,roll.x*.29)*smoothstep(-.85,.85,h);
        }
        if(burst)uv=flow+p*(1.9+age*.48);
        float4 coarse=N34(uv);
        float4 fine=N34(uv.zxy*2.36+1.35*(coarse.xyz-.5)+3.71);
        float noise=plume?.73*coarse.w+.27*fine.y:.59*coarse.w+.41*fine.y;
        float detail=fine.z;
        [branch] if((plume||projected>16) && HL_STEPS>=9){
            float4 curl=N34(uv.yzx*5.35+fine.zxy*1.72+coarse.xyz);
            detail=dot(curl.xz,float2(.7,.3));
            noise+=(detail-.5)*(plume?.11:.24);
        }
        float ridge=abs(fine.x-.5);
        float y=saturate(.5+.5*dot(p,axis));
        float radial=dot(p,p);
        float density,temp;
        if(plume){
            // A continuous fuel bed supports broad, uneven peaks. Horizontal
            // variation sets local flame height instead of a single cone.
            float2 q=float2(dot(p,bend),dot(p,tangent));
            float lift=smoothstep(.11,.83,y);
            float2 bent=q+(coarse.xy-.5)*(.08+.27*lift)+roll*.087*lift;
            float radius=length(bent*float2(.97,1.08));
            float edge=noise-.5;
            float skirt=.75-.32*y-.19*lift+edge*(.23+.46*lift)-radius;
            float rim=smoothstep(-.14,.12,skirt+(detail-.5)*(.039+.096*lift));
            float fold=1-abs(2*fine.w-1);
            float peaks=.70-.41*radius+edge*.65+(coarse.z-.5)*.24+(fine.x-.5)*.21+(fold-.5)*.14;
            float crown=y-peaks;
            float burn=rim*(1-smoothstep(-.11,.095,crown));
            float rootFade=smoothstep(.01,.091,y);
            float soot=smoothstep(.51,.82,y)*smoothstep(-.22,.28,.54-radius+edge*.86);
            density=rootFade*(burn*1.38+soot*.29*i.c.w*(1-smoothstep(.67,.99,y-edge*.36)));
            // Irregular bright seams and cooler pockets persist as the crest rolls.
            float seam=.49*(fold-.57)+.26*(fine.z-.5)+.20*(detail-.5);
            float core=.59+.42*skirt-.38*y+.46*edge+seam*(.50+.62*lift);
            core-=.26*smoothstep(.55,.95,coarse.x)*smoothstep(.15,.55,y);
            temp=saturate(core*smoothstep(.0,.54,burn));
        } else if(burst){
            // A single expanding hot interior. Combustion recedes under a rolling soot shell.
            float3 lobe=p+(coarse.xyz-.5)*.36+(fine.xyz-.5)*.15;
            float body=1-dot(lobe,lobe)+(noise-.53)*.92+(detail-.5)*.30;
            float cool=smoothstep(.37,1.92,age);
            float shell=smoothstep(.05,.70,body);
            density=shell*(1.12-.46*cool)*lerp(1,i.c.w,cool);
            float thermal=.66+.58*body-.32*y+(fine.z-.5)*.59+(detail-.5)*.30;
            temp=saturate(thermal+.24*(1-smoothstep(.01,.20,age))-cool*1.19);
        } else {
            float billow=1-radial+(noise-.51)*1.75+(ridge-.24)*.76;
            density=smoothstep(.12,.83,billow);
            temp=saturate(heat*(1.29-.72*radial-.48*y+.68*(fine.z-.5)+.46*(detail-.5)-.38*ridge)-.18);
        }
        density*=saturate((1-radial)*5);
        if(density<.003)continue;
        float sunPath=max(0,sqrt(saturate(1-radial+dot(p,sunLocal)*dot(p,sunLocal)))-dot(p,sunLocal));
        float shade=exp2(-sunPath*(1.56+noise));
        float folds=saturate(.49+(coarse.y-fine.w)*.58+(detail-.5)*.42);
        shade*=.60+1.1*folds;
        float3 ambient=lerp(AmbD.rgb,AmbU.rgb,.25+.65*y);
        float3 light=ambient*(.58+.52*shade)+SunC.rgb*shade*(.50+facing*.74)+lighting*(1.32-.8*y);
        float3 soot=baseCol*(light*1.82+Scr.z*.32)*(.53+ridge*.92+folds*.65);
        float3 glow=Hot(temp,(int)Ext.x)*(.93+.15*temp);
        float3 radiance=lerp(soot,glow,smoothstep(.02,.42,temp));
        float extinction=density*fade*stepLen*(burst?2.45:(flame?3.7:1.66+.8*heat))/max(.6,speed);
        float absorb=1-exp2(-1.442695*extinction);
        sum+=transmission*absorb*radiance;
        transmission*=1-absorb;
        if(transmission<.022)break;
    }
    float alpha=1-transmission;
    if(alpha<.003&&spill.r<.001)discard;
    return float4(lerp(sky*alpha,sum,haze)+transmission*spill,alpha);
}

