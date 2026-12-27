using NavalCombat.Avalonia.Controls;
using NavalCombat.Avalonia.Services;
using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    sealed class ShotEffect
    {
        public Vector3 Start,End,Direction,TargetLocal;
        public bool Impact;
        public ShipLog Target;
    }
    readonly Dictionary<GunneryShellVisual,ShotEffect> shotEffects=new();
    readonly HashSet<GunneryShellVisual> retainedShots=new();
    readonly List<GunneryShellVisual> expiredShots=new();
    readonly System.Random effectRandom=new(7419);
    ParticleSystem muzzleFlash,muzzleSmoke,waterSpray,waterFoam;
    ParticleSystem[] gunneryParticles;
    // The dense jet breaks up sooner than free-falling droplets. Compress its
    // arc in time, keeping the peak height and the full mist lifetime.
    const float ColumnRate=1.6f;
    int smokeSeaState=-1;
    Material particleMaterial;
    Transform gunneryEffectRoot;
    float RandomEffect(float min,float max)=>Mathf.Lerp(min,max,(float)effectRandom.NextDouble());
    ParticleSystem CreateGunneryParticles(string name,float gravity,float growth)
    {
        var ps=Child(name,gunneryEffectRoot).gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.playOnAwake=false;main.loop=false;main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.maxParticles=8192;main.gravityModifier=gravity;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
        var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
        var color=ps.colorOverLifetime;color.enabled=true;
        var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.75f,.35f),new GradientAlphaKey(0,1)});color.color=gradient;
        var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,growth));
        var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=particleMaterial;
        renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.maxParticleSize=1;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }
    void EnsureGunneryEffects()
    {
        if(gunneryEffectRoot!=null)return;
        gunneryEffectRoot=Child("Gunnery particles (shared battlefield)",lineRoot.parent);
        particleMaterial=new Material(Resources.Load<Shader>("Naval/GunneryParticle"));
        particleMaterial.SetTexture("_DensityNoise",Resources.Load<Texture2D>("Naval/FunnelNoise"));
        muzzleFlash=CreateGunneryParticles("Muzzle flashes",0,.15f);
        var flashProperties=new MaterialPropertyBlock();flashProperties.SetFloat("_Emissive",1);
        muzzleFlash.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(flashProperties);
        muzzleSmoke=CreateGunneryParticles("Gun smoke",0,3);
        var smokeSize=muzzleSmoke.sizeOverLifetime;
        smokeSize.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(
            new Keyframe(0,.65f,0,13),new Keyframe(.2f,2.35f,2,2),new Keyframe(1,3.5f)));
        var smokeMotion=muzzleSmoke.velocityOverLifetime;
        smokeMotion.enabled=true;
        smokeMotion.space=ParticleSystemSimulationSpace.World;
        smokeMotion.speedModifier=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(
            new Keyframe(0,1,0,-7),new Keyframe(.2f,.13f,-.45f,-.45f),new Keyframe(1,.045f)));
        var smokeFade=muzzleSmoke.colorOverLifetime;
        var fade=new Gradient();
        fade.alphaKeys=new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.62f,.18f),
            new GradientAlphaKey(.14f,.55f),new GradientAlphaKey(0,1)};
        smokeFade.color=fade;
        waterSpray=CreateGunneryParticles("Shell splash spray",ColumnRate*ColumnRate,.55f);
        var jet=waterSpray.GetComponent<ParticleSystemRenderer>();
        jet.renderMode=ParticleSystemRenderMode.Stretch;
        jet.velocityScale=.12f;
        jet.lengthScale=1.4f;
        waterFoam=CreateGunneryParticles("Shell splash mist",0,3);
        CreateDamageParticles();
        gunneryParticles=new[]{muzzleFlash,muzzleSmoke,waterSpray,waterFoam,
            impactSparks,impactChunks,impactSmoke,blastFlame,fireSmoke};
    }
    void UpdateGunSmokeDrift()
    {
        int sea=Math.Clamp(Session.GameState.scenarioState.seaStateBeaufort,0,12);
        if(smokeSeaState==sea)return;
        smokeSeaState=sea;
        // Match the funnel plume's swell direction. Compensate for speedModifier
        // so the wind takes over as the muzzle jet slows.
        var drift=new AnimationCurve(new Keyframe(0,0),new Keyframe(.2f,5,22,22),new Keyframe(1,22));
        var motion=muzzleSmoke.velocityOverLifetime;
        motion.x=new ParticleSystem.MinMaxCurve(.86f*sea*.65f,drift);
        motion.y=new ParticleSystem.MinMaxCurve(1.6f,drift);
        motion.z=new ParticleSystem.MinMaxCurve(.51f*sea*.65f,drift);
    }
    void Emit(ParticleSystem ps,Vector3 position,Vector3 velocity,float size,float life,Color color)
    {
        ps.Emit(new ParticleSystem.EmitParams{position=position,velocity=velocity,startSize=size,startLifetime=life,startColor=color,randomSeed=(uint)effectRandom.Next(1,int.MaxValue)},1);
        ps.Pause(false);
    }
    ShotEffect ResolveShotEffect(GunneryShellVisual shell)
    {
        var shot=shell.Shot;
        var source=Session.GameState.shipLogs.FirstOrDefault(s=>s.objectId==shot.ShooterId);
        var target=Session.GameState.shipLogs.FirstOrDefault(s=>s.objectId==shot.TargetId);
        var effect=new ShotEffect{Target=target,Start=Project(shot.ShooterLatitudeDeg,shot.ShooterLongitudeDeg)+Vector3.up*10,
            End=Project(shot.TargetLatitudeDeg,shot.TargetLongitudeDeg)+Vector3.up*(shot.Hit?6:0)};

        if(source!=null)
        {
            effect.Start=DisplayPosition(source)+Vector3.up*10;
            // Resolve even if the chart has not needed to instantiate this vessel's model.
            if(!shell.Muzzle.HasValue && shot.WeaponKind==GunneryWeaponKind.Battery)
            {
                var pose=ShipLayoutMesh.UpdatePose(source,paintYear);
                if(pose.Mounts.TryGetValue(shot.WeaponId,out var index)&&pose.Recoils[index].Length>0)
                    shell.Muzzle=pose.Model.Muzzle(index,shell.BarrelSequence%pose.Recoils[index].Length,pose.Angles[index],DisplayHeading(source));
            }
            if(shell.Muzzle is {} muzzle)
            {
                effect.Start=DisplayPosition(source)+new Vector3(muzzle.Offset.X,muzzle.Offset.Z,muzzle.Offset.Y)*ShipScale(source);
                effect.Direction=new Vector3(muzzle.Direction.X,muzzle.Direction.Z,muzzle.Direction.Y);
            }
        }
        if(shot.Hit&&target!=null)
            effect.TargetLocal=ImpactLocal(shot,target,effect.Start);
        else if(!shot.Hit)
        {
            // Sample once in ship coordinates. The target can move a full ship length
            // between the model's shot resolution and the visual impact at high speed.
            var dimensions=target==null?(Length:80f,Beam:12f):NavalShipMesh.Dimensions(target.shipClass);
            float side=RandomEffect(0,1)<.5f?-1:1;
            effect.TargetLocal=new Vector3(side*RandomEffect(dimensions.Beam*.5f+12,dimensions.Beam*.5f+70),0,RandomEffect(-dimensions.Length*.65f,dimensions.Length*.65f));
            if(target==null)effect.End+=effect.TargetLocal;
        }
        UpdateShotEndpoint(effect,shot.Hit);
        if(effect.Direction.sqrMagnitude<.1f)effect.Direction=(effect.End-effect.Start).normalized;
        return effect;
    }
    void UpdateShotEndpoint(ShotEffect effect,bool hit)
    {
        var target=effect.Target;
        if(target==null||!Session.CanDisplay(target))return;
        // Water stays level even when the hull is rolling or sinking.
        effect.End=hit ? DamagePoint(target,effect.TargetLocal)
            : DisplayPosition(target)+Quaternion.Euler(0,DisplayHeading(target),0)*effect.TargetLocal*ShipScale(target);
    }
    void FireMuzzle(GunneryShellVisual shell,ShotEffect effect)
    {
        float caliber=Mathf.Clamp((float)shell.Shot.ShellDiameterInch,1,18);
        for(int i=0;i<7;i++)Emit(muzzleFlash,effect.Start+effect.Direction*i*caliber*.16f,effect.Direction*8,
            caliber*(.65f-i*.065f),RandomEffect(.07f,.16f),new Color(1,.75f,.23f,.95f));
        for(int i=0;i<10;i++)Emit(muzzleSmoke,effect.Start+effect.Direction*RandomEffect(0,caliber*.6f),
            effect.Direction*(RandomEffect(12,46)*Mathf.Sqrt(caliber/12))+new Vector3(RandomEffect(-5,5),RandomEffect(1,9),RandomEffect(-5,5)),
            caliber*RandomEffect(.3f,.6f),RandomEffect(1.2f,2.5f),new Color(.55f,.54f,.5f,.5f));
    }
    void Splash(GunneryShellVisual shell,ShotEffect effect)
    {
        float caliber=Mathf.Clamp((float)shell.Shot.ShellDiameterInch,1,18);
        float height=5+caliber*2;
        float maxUp=Mathf.Sqrt(2*9.81f*height);
        for(int i=0;i<64;i++)
        {
            bool crown=i<12;
            float angle=RandomEffect(0,Mathf.PI*2),spread=crown?RandomEffect(5,11):RandomEffect(.15f,2.65f);
            // Distribute the column from its foot to its peak, with jitter
            // inside each band. A separate set of jets breaks out radially.
            float up=maxUp*(crown?RandomEffect(.16f,.44f):Mathf.Lerp(.14f,1,(i-12+RandomEffect(0,1))/52));
            Emit(waterSpray,effect.End+Vector3.up*.3f,new Vector3(Mathf.Cos(angle)*spread,up,Mathf.Sin(angle)*spread)*ColumnRate,
                RandomEffect(.6f,1.9f)*(1+caliber*.1f),up*2/(9.81f*ColumnRate),new Color(.85f,.93f,.96f,.86f));
        }
        for(int i=0;i<20;i++)
        {
            float angle=RandomEffect(0,Mathf.PI*2);
            Emit(waterFoam,effect.End+Vector3.up*.7f,new Vector3(Mathf.Cos(angle),RandomEffect(.04f,.44f),Mathf.Sin(angle))*RandomEffect(1,3),
                RandomEffect(1,3)*(1+caliber*.15f),maxUp*2/9.81f*RandomEffect(.55f,1),new Color(.82f,.91f,.94f,.34f));
        }
    }
    void UpdateGunneryEffects()
    {
        if(Gunfire.BridgeShells.Count>0||queuedBlasts.Count>0)EnsureGunneryEffects();
        float dt=visualSeconds*Mathf.Clamp(Mathf.Sqrt((int)Session.Speed),1,4);
        if(gunneryEffectRoot!=null&&dt>0)
        {
            UpdateGunSmokeDrift();
            foreach(var ps in gunneryParticles)
                if(ps.particleCount>0)ps.Simulate(ps==muzzleFlash?visualSeconds:dt,false,false,false);
        }
        UpdateBlasts(dt);
        retainedShots.Clear();
        int flashBudget=96,splashBudget=96,hitBudget=64;
        foreach(var shell in Gunfire.BridgeShells)
        {
            if(!Session.CanPresentShot(shell.Shot))continue;
            retainedShots.Add(shell);
            if(!shotEffects.TryGetValue(shell,out var effect))
            {
                effect=ResolveShotEffect(shell);shotEffects.Add(shell,effect);
                if(shell.ElapsedWallSeconds<.25&&flashBudget-->0)FireMuzzle(shell,effect);
            }
            else if(!effect.Impact)
                UpdateShotEndpoint(effect,shell.Shot.Hit);
            if(!effect.Impact&&shell.ElapsedWallSeconds<shell.DurationWallSeconds)
                HoldIgnitions(shell.Shot.Outcome);
            if(!effect.Impact&&shell.ElapsedWallSeconds>=shell.DurationWallSeconds)
            {
                effect.Impact=true;
                if(!shell.Shot.Hit){if(splashBudget-->0)Splash(shell,effect);}
                else if(effect.Target!=null)
                {
                    if(hitBudget-->0)ShellImpact(shell.Shot,effect);
                    PresentDamage(effect.Target,shell.Shot.Outcome,effect.TargetLocal);
                }
            }
        }
        UpdateShipFires(dt);
        expiredShots.Clear();foreach(var pair in shotEffects)if(!retainedShots.Contains(pair.Key))expiredShots.Add(pair.Key);
        foreach(var shell in expiredShots)shotEffects.Remove(shell);
    }
    void ResetGunneryEffects()
    {
        shotEffects.Clear();retainedShots.Clear();expiredShots.Clear();
        ResetBattleDamage();
        if(gunneryEffectRoot!=null)foreach(var ps in gunneryParticles)ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
    }
}
}
