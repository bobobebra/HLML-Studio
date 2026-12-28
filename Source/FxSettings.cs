using System;

namespace HLML {
  // Effective visual settings derived from Tuning. Presets choose a compile-time shader tier;
  // Custom compiles one extra variant. Adaptive scaling only changes visual work, never gameplay.
  public sealed class FxSettings {
    internal static readonly int[] TierSteps={5,8,12,18};
    internal static readonly int[] TierShadow={1,2,3,4};
    internal static readonly int[] TierMaxVolumes={48,80,128,176};
    internal static readonly int[] TierFireDetail={0,1,1,1};
    internal static readonly int[] TierSmokeDetail={0,1,1,2};
    internal static readonly int[] TierDistortion={50,80,100,100};
    internal static readonly int[] TierLightBoost={70,90,100,115};
    internal static readonly int[] TierSmokeLife={100,110,120,145};
    internal static readonly int[] TierDebris={60,85,100,125};

    public int Preset;
    public bool VolumesEnabled;
    public bool Custom,CustomCompileFailed;
    public bool CustomCompiled;
    public int BaseTier;       // 0..3 preset tier, 4 custom, -1 off
    public int ActiveTier;     // adaptive tier: 0..4, or 0..3 when degraded
    public int ActiveShader;   // index into compiled shader variants: 0..3 preset, 4 custom
    public int BaseRaySteps,BaseShadowSteps,BaseFireDetail,BaseSmokeDetail,BaseMaxVolumes;
    public int BaseDistortion,BaseLightBoost,BaseSmokeLife,BaseDebris;
    public int ActiveRaySteps,ActiveShadowSteps,ActiveFireDetail,ActiveSmokeDetail,ActiveMaxVolumes;
    public int ActiveDistortion,ActiveLightBoost,ActiveSmokeLife,ActiveDebris;
    public int VolumetricShadows;
    public bool AdaptiveOn;
    public float DensityScale=1f,SmokeScale=1f,EmberScale=1f,Throttle=1f;

    public void Configure(Tuning t){
      Preset=t.Preset;VolumesEnabled=Preset!=0;Custom=Preset==5;CustomCompileFailed=false;
      DensityScale=t.Density/100f;SmokeScale=t.Smoke/100f;EmberScale=t.Embers/100f;
      VolumetricShadows=t.VolumetricShadows;AdaptiveOn=t.AdaptiveQuality!=0;
      BaseRaySteps=t.RaySteps;BaseShadowSteps=t.ShadowSteps;BaseFireDetail=t.FireDetail;BaseSmokeDetail=t.SmokeDetail;
      BaseMaxVolumes=t.MaxVolumes;BaseDistortion=t.Distortion;BaseLightBoost=t.LightBoost;
      BaseSmokeLife=t.SmokeLife;BaseDebris=t.Debris;
      if(!VolumesEnabled){BaseTier=-1;ActiveTier=-1;ActiveShader=0;Throttle=1f;ApplyTier(-1);return;}
      BaseTier=Custom?4:(Preset-1);CustomCompiled=false;Throttle=1f;ApplyTier(BaseTier);
    }
    public void ApplyTier(int tier){
      ActiveTier=tier;
      if(tier<0){ActiveShader=0;ActiveRaySteps=0;ActiveShadowSteps=0;ActiveMaxVolumes=0;ActiveDistortion=0;ActiveLightBoost=0;ActiveSmokeLife=100;ActiveDebris=0;ActiveFireDetail=0;ActiveSmokeDetail=0;return;}
      if(tier>=4&&CustomCompileFailed){
        // The custom variant did not compile at runtime: report and budget the nearest default tier honestly.
        int idx=NearestPresetIndex(BaseRaySteps);ActiveShader=idx;
        ActiveRaySteps=TierSteps[idx];ActiveShadowSteps=VolumetricShadows!=0?TierShadow[idx]:0;
        ActiveFireDetail=TierFireDetail[idx];ActiveSmokeDetail=TierSmokeDetail[idx];ActiveMaxVolumes=Math.Min(BaseMaxVolumes,TierMaxVolumes[idx]);
        ActiveDistortion=TierDistortion[idx];ActiveLightBoost=TierLightBoost[idx];ActiveSmokeLife=TierSmokeLife[idx];ActiveDebris=TierDebris[idx];
      }else if(tier>=4){
        ActiveShader=CustomCompiled?4:NearestPresetIndex(BaseRaySteps);
        ActiveRaySteps=BaseRaySteps;ActiveShadowSteps=VolumetricShadows!=0?BaseShadowSteps:0;
        ActiveFireDetail=BaseFireDetail;ActiveSmokeDetail=BaseSmokeDetail;ActiveMaxVolumes=BaseMaxVolumes;
        ActiveDistortion=BaseDistortion;ActiveLightBoost=BaseLightBoost;ActiveSmokeLife=BaseSmokeLife;ActiveDebris=BaseDebris;
      }else{
        ActiveShader=tier;
        ActiveRaySteps=TierSteps[tier];ActiveShadowSteps=VolumetricShadows!=0?TierShadow[tier]:0;
        ActiveFireDetail=TierFireDetail[tier];ActiveSmokeDetail=TierSmokeDetail[tier];ActiveMaxVolumes=TierMaxVolumes[tier];
        ActiveDistortion=TierDistortion[tier];ActiveLightBoost=TierLightBoost[tier];ActiveSmokeLife=TierSmokeLife[tier];ActiveDebris=TierDebris[tier];
      }
      if(Throttle<0.999f){
        ActiveMaxVolumes=Math.Max(1,Math.Min(ActiveMaxVolumes,(int)Math.Round(ActiveMaxVolumes*Throttle)));
        ActiveDistortion=(int)Math.Round(ActiveDistortion*Throttle);
        ActiveSmokeLife=(int)Math.Round(ActiveSmokeLife*(0.75f+0.25f*Throttle));
      }
    }
    public int LowerTier(){
      if(ActiveTier>=4)return NearestLowerPreset(BaseRaySteps);
      if(ActiveTier>0)return ActiveTier-1;
      return 0;
    }
    public static int NearestPresetIndex(int steps){
      if(steps<=8)return steps<=6?0:1;
      if(steps<=12)return 2;
      return 3;
    }
    public static int NearestLowerPreset(int steps){
      if(steps>=18)return 2;   // high before ultra for a visible step
      if(steps>=12)return 1;
      if(steps>=8)return 0;
      return 0;
    }
    public string Summary{
      get{
        string name=Tuning.PresetName(Preset);
        return name+"   /   Ray "+ActiveRaySteps+"   /   Shadow "+ActiveShadowSteps+"   /   Distortion "+ActiveDistortion+"%   /   Lights "+ActiveLightBoost+"%";
      }
    }
  }
}
