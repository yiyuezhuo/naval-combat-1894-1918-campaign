using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    const int MaxFireLights=8;
    readonly List<(ShipLog ship,Vector3 center,float radius,float power,float duration,float start)> pulses=new();
    readonly List<(Vector3 center,float radius,float power)> fireLights=new();
    readonly List<(float score,int index)> rankedFires=new();
    readonly Vector4[] firePositions=new Vector4[MaxFireLights],fireColors=new Vector4[MaxFireLights];

    void Pulse(ShipLog ship,Vector3 point,float radius,float duration,float power)
    {
        pulses.Add((ship,point,radius,power,duration,fireTime));
        fireLights.Add((point,radius,power));
    }

    void AdvancePulses(float dt)
    {
        fireTime+=dt;
        fireLights.Clear();
        for(int i=pulses.Count-1;i>=0;i--)
        {
            var p=pulses[i];
            float fade=1-(fireTime-p.start)/p.duration;
            if(fade<=0||!Session.CanDisplay(p.ship)){pulses.RemoveAt(i);continue;}
            fireLights.Add((p.center,p.radius,p.power*fade));
        }
    }

    void ApplyFirelight(Camera camera)
    {
        int count=Math.Min(MaxFireLights,fireLights.Count);
        if(count<fireLights.Count)
        {
            rankedFires.Clear();
            for(int i=0;i<fireLights.Count;i++)
            {
                var light=fireLights[i];
                float score=(camera.transform.position-light.center).sqrMagnitude/
                    Mathf.Max(.01f,light.radius*light.radius*light.power);
                rankedFires.Add((score,i));
            }
            rankedFires.Sort();
        }
        for(int i=0;i<count;i++)
        {
            var light=fireLights[count<fireLights.Count?rankedFires[i].index:i];
            var p=light.center;
            firePositions[i]=new Vector4(p.x,p.y,p.z,1/light.radius);
            fireColors[i]=new Vector4(1,.23f,.028f,0)*light.power;
        }
        void Apply(Material m)
        {
            if(!m)return;
            m.SetInt("_FireCount",count);
            if(count==0)return;
            m.SetVectorArray("_FirePosition",firePositions);
            m.SetVectorArray("_FireColor",fireColors);
        }
        Apply(shipMaterial);Apply(seaMaterial);Apply(particleMaterial);Apply(funnelMaterial);
    }
}
}
