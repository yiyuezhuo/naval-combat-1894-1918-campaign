using CoreUtils;
using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    internal event Action<Vector3> LargeExplosionPresented;
    readonly Queue<ShipBlastEvent> queuedBlasts=new();
    readonly HashSet<ShipLog> explodedShips=new();
    readonly HashSet<string> pendingFires=new();
    readonly Dictionary<string,Vector3> ignitionPoints=new();
    ParticleSystem impactSparks,impactChunks,impactSmoke,blastFlame,fireSmoke;
    Vector3 SmokeWind=>new Vector3(.86f,0,.51f)*(.65f*Math.Clamp(Session.GameState.scenarioState.seaStateBeaufort,0,12));

    void CreateDamageParticles()
    {
        impactSparks=CreateGunneryParticles("Incandescent fragments",1,.2f);
        var streak=impactSparks.GetComponent<ParticleSystemRenderer>();
        streak.renderMode=ParticleSystemRenderMode.Stretch;
        streak.sortingOrder=3;
        streak.velocityScale=.055f;streak.lengthScale=1.2f;
        var properties=new MaterialPropertyBlock();
        properties.SetFloat("_Emissive",1);
        streak.SetPropertyBlock(properties);
        impactChunks=CreateGunneryParticles("Armour fragments",1,.6f);
        var debris=impactChunks.GetComponent<ParticleSystemRenderer>();
        debris.renderMode=ParticleSystemRenderMode.Stretch;
        debris.velocityScale=.024f;debris.lengthScale=1;
        debris.sortingOrder=3;
        impactSmoke=CreateGunneryParticles("Impact dust and smoke",0,3.8f);
        fireSmoke=CreateGunneryParticles("Burning ship smoke",0,4);
        blastFlame=CreateGunneryParticles("Blast fireballs",0,1.65f);
        properties.SetFloat("_Heat",1);
        var flame=blastFlame.GetComponent<ParticleSystemRenderer>();
        flame.sortingOrder=2;
        flame.SetPropertyBlock(properties);
        var spin=blastFlame.main;
        spin.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
        var fade=blastFlame.colorOverLifetime;
        var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),
            new GradientColorKey(new Color(1,.81f,.44f),.31f),
            new GradientColorKey(new Color(.88f,.5f,.12f),.67f),
            new GradientColorKey(new Color(.23f,.1f,.055f),1)},
            new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.94f,.35f),
                new GradientAlphaKey(.36f,.72f),new GradientAlphaKey(0,1)});
        fade.color=gradient;
    }

    Vector3 Radial(float radius)
    {
        float angle=RandomEffect(0,Mathf.PI*2);
        return new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
    }

    void Fragments(Vector3 origin,Vector3 outward,float scale,int count,float lifetime)
    {
        for(int i=0;i<count;i++)
        {
            bool spark=i%4!=3;
            Vector3 velocity=(Radial(RandomEffect(2,16))+Vector3.up*RandomEffect(1,20)+outward*RandomEffect(4,16))*scale;
            Emit(spark?impactSparks:impactChunks,origin,velocity,scale*RandomEffect(.13f,.44f)*(spark?1:1.7f),
                lifetime*RandomEffect(.26f,1),spark?new Color(1,RandomEffect(.48f,.95f),.13f):new Color(.065f,.06f,.05f));
        }
    }

    void Fireball(ShipLog ship,Vector3 origin,float size,float duration,int count)
    {
        Pulse(ship,origin,size*2.7f,Mathf.Min(.15f,duration*.5f),size>30?9:3);
        for(int i=0;i<count;i++)
        {
            Vector3 offset=Radial(RandomEffect(0,.52f))+Vector3.up*RandomEffect(-.06f,.72f);
            Emit(blastFlame,origin+offset*(size*.16f),offset*(size/duration),
                size*RandomEffect(.31f,.73f),duration*RandomEffect(.62f,1),Color.white);
        }
    }

    void ShellImpact(GunneryShotResolvedEvent shot,ShotEffect hit)
    {
        bool rapid=shot.WeaponKind==GunneryWeaponKind.RapidFiring;
        bool through=shot.Penetration==HitPenDetType.PassThrough;
        bool he=shot.Ammunition==AmmunitionType.HighExplosive&&shot.Armor!=ArmorLocation.Ineffective;
        bool explosive=!rapid&&(he||shot.Penetration==HitPenDetType.PenetrateWithDetonate);
        float scale=ShipScale(hit.HitTarget)*(rapid?.32f:Mathf.Clamp(Mathf.Sqrt((float)shot.ShellDiameterInch/9),.44f,1.55f));
        var outward=(hit.Start-hit.End).normalized;
        float size=he?14:explosive?10:through?4:2;
        var flash=hit.End+outward*(scale*size*.09f);
        Fireball(hit.HitTarget,flash,scale*size,explosive?.46f:.12f,explosive?12:3);
        Fragments(hit.End,outward,scale,rapid?6:explosive?36:19,rapid?.36f:explosive?1.25f:.64f);
        float life=rapid?.8f:explosive?4:through?2:1.5f;
        var wind=SmokeWind;
        for(int i=0;i<(rapid?3:explosive?16:7);i++)
        {
            var v=Radial(RandomEffect(0,he?4:2))+outward*RandomEffect(.2f,2)+Vector3.up*RandomEffect(.45f,explosive?5:2);
            Emit(impactSmoke,hit.End+v*(.2f*scale),wind+v*scale,scale*RandomEffect(1.8f,explosive?6:3),
                RandomEffect(life*.48f,life),explosive?new Color(.1f,.085f,.078f,.76f):new Color(.42f,.4f,.38f,.58f));
        }
        if(through&&!explosive&&shot.Armor is ArmorLocation.MainBelt or ArmorLocation.BeltEnd)
        {
            var exit=hit.HitLocal;
            exit.x=-exit.x;
            Fragments(DamagePoint(hit.HitTarget,exit),-outward,scale*.7f,10,.55f);
        }
    }

    void TorpedoImpact(ShipLog ship,Vector3 local)
    {
        float scale=ShipScale(ship);
        Vector3 point=DamagePoint(ship,local);
        Fireball(ship,point+Vector3.up*scale*2,19*scale,.58f,16);
        Fragments(point,Vector3.up,1.5f*scale,60,2);
        // A broad fan with a dense central jet, followed by a spreading foam ring.
        for(int i=0;i<200;i++)
        {
            float spread=RandomEffect(0,1);
            float up=RandomEffect(6,35)*(1-.57f*spread*spread)*Mathf.Sqrt(scale);
            Vector3 lateral=Radial(spread*12*Mathf.Sqrt(scale));
            Emit(waterSpray,point+lateral*.13f,(lateral+Vector3.up*up)*ColumnRate,
                RandomEffect(2.5f,6.8f)*scale,2*up/(9.81f*ColumnRate),new Color(.86f,.92f,.96f,.94f));
        }
        for(int i=0;i<80;i++)
        {
            var v=Radial(RandomEffect(2.8f,4.8f)*scale);
            Emit(waterFoam,point+v+Vector3.up*.3f,v,scale*RandomEffect(3,6),RandomEffect(5,9),new Color(.83f,.93f,.96f,.61f));
        }
        BlastSmoke(point,scale,16,7);
    }

    void BlastSmoke(Vector3 origin,float scale,int count,float lifetime)
    {
        var wind=SmokeWind;
        for(int i=0;i<count;i++)
        {
            Vector3 velocity=Radial(RandomEffect(0,2.4f))+Vector3.up*RandomEffect(1.3f,6);
            Emit(impactSmoke,origin+Radial(RandomEffect(0,5)*scale),velocity*scale+wind,
                RandomEffect(4,10)*scale,RandomEffect(lifetime*.35f,lifetime),new Color(.086f,.081f,.078f,.74f));
        }
    }

    void PresentDamage(ShipLog ship,DamageOutcome outcome,Vector3? local)
    {
        if(outcome==null)return;
        if(outcome.Ignitions!=null&&local.HasValue)
            foreach(var id in outcome.Ignitions)ignitionPoints[id]=local.Value;
        // A failed damage-control roll can recur on an already wrecked ship.
        if(outcome.Explosion==Catastrophe.None||!explodedShips.Add(ship))return;
        var hull=new DamageHull(ship);
        float station=local?.z/hull.Length??(outcome.Explosion==Catastrophe.Cargo?-.12f:.25f);
        var origin=DamagePoint(ship,hull.Deck(station,0));
        LargeExplosionPresented?.Invoke(origin);
        float scale=ShipScale(ship)*Mathf.Clamp(hull.Length/110,.65f,1.55f);
        Fireball(ship,origin,48*scale,.85f,46);
        Fragments(origin,Vector3.up,scale*2.6f,170,2.1f);
        BlastSmoke(origin,scale*2.4f,74,29);
    }

    void HoldIgnitions(DamageOutcome outcome)
    {
        if(outcome?.Ignitions!=null)foreach(var id in outcome.Ignitions)pendingFires.Add(id);
    }
    void QueueBlast(ShipBlastEvent blast)=>queuedBlasts.Enqueue(blast);
    void UpdateBlasts(float dt)
    {
        AdvancePulses(dt);
        pendingFires.Clear();
        ignitionPoints.Clear();
        foreach(var shot in queuedShots)HoldIgnitions(shot.Outcome);
        while(queuedBlasts.Count>0&&queuedBlasts.Peek().ResolutionTime<=displayTime)
        {
            var blast=queuedBlasts.Dequeue();
            var ship=EntityManager.Instance.Get<ShipLog>(blast.TargetId);
            if(ship==null||!Session.CanDisplay(ship))continue;
            Vector3? local=null;
            if(blast.TorpedoHeadingDeg.HasValue)
            {
                local=TorpedoLocal(blast,ship);
                TorpedoImpact(ship,local.Value);
            }
            PresentDamage(ship,blast.Outcome,local);
        }
        foreach(var blast in queuedBlasts)HoldIgnitions(blast.Outcome);
    }
}
}
