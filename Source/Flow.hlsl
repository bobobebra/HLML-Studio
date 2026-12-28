// Fixed 1/60 s steps. Horizontal boundaries wrap. The bottom guard row holds
// the inlet clock. The top is an open outflow. Velocity is in cells per step.
Texture3D<float4> state : register(t0);
Texture3D<float2> pressure : register(t1);
RWTexture3D<float4> nextState : register(u0);
RWTexture3D<float2> nextPressure : register(u1);
SamplerState linearFlow : register(s0);
static const float3 dims=float3(40,56,40);
int3 cell(int3 p) {return int3((p.x+40)%40,clamp(p.y,1,55),(p.z+40)%40);}
float3 vel(int3 p){return state[cell(p)].xyz;}
float pr(int3 p){return pressure[cell(p)].x;}
static const int3 X=int3(1,0,0),Y=int3(0,1,0),Z=int3(0,0,1);
[numthreads(4,4,4)]
void Advect(uint3 id:SV_DispatchThreadID){
    int3 p=id;
    float tick=state[int3(0,0,0)].w;
    if(id.y==0){nextState[id]=float4(0,0,0,tick>=1799?0:tick+1);return;}
    float3 from=float3(id)+0.5-vel(p);
    from.y=max(1.5,from.y);
    float4 a=state.SampleLevel(linearFlow,from/dims,0);
    float t=tick*0.0034906585;
    float2 q=float2(id.x,id.z)*0.15707963;
    // Unsteady fuel supply with several spatial scales and no rotating coordinate frame.
    float feed=saturate(0.52+0.29*sin(3*q.x+37*t+sin(2*q.y+9*t))
                       +0.26*cos(4*q.y-29*t+sin(q.x*4-15*t))+0.18*sin(5*q.x+3*q.y+52*t));
    float inlet=saturate((5.0-id.y)*0.4);
    float heat=lerp(a.w*0.982,0.12+feed*0.88,inlet);
    float3 v=a.xyz*0.963;
    v.y+=0.136*heat-0.007;
    v.xz+=0.082*heat*float2(sin(q.y*3+id.y*.23+21*t),cos(q.x*4-id.y*.21-26*t));
    v.y=lerp(v.y,0.53+feed*0.96,inlet);
    nextState[id]=float4(clamp(v,-2.1,2.1),heat);
}
[numthreads(4,4,4)]
void Divergence(uint3 id:SV_DispatchThreadID){
    int3 p=id;
    float div=0.5*((vel(p+X)-vel(p-X)).x+(vel(p+Y)-vel(p-Y)).y+(vel(p+Z)-vel(p-Z)).z);
    nextPressure[id]=float2(-div/6,div);
}
[numthreads(4,4,4)]
void Relax(uint3 id:SV_DispatchThreadID){
    int3 p=id;float d=pressure[id].y;
    nextPressure[id]=float2((pr(p-X)+pr(p+X)+pr(p-Y)+pr(p+Y)+pr(p-Z)+pr(p+Z)-d)/6,d);
}
[numthreads(4,4,4)]
void Project(uint3 id:SV_DispatchThreadID){
    int3 p=id;float4 a=state[id];
    if(id.y>1)a.xyz-=0.5*float3(pr(p+X)-pr(p-X),pr(p+Y)-pr(p-Y),pr(p+Z)-pr(p-Z));
    nextState[id]=a;
}