using System;
using System.Collections.Generic;
using IK;
using UnityEngine;

namespace Gallop.Live
{
    public sealed class LiveLimbIKRuntime
    {
        public enum UpdatePhase { LateUpdate=0,PreLateUpdateIK1=1 }
        public readonly LiveGallopTwoBoneIKRuntime[] Limbs=new LiveGallopTwoBoneIKRuntime[4];
        public LiveIKCollisionRuntime Collision;
        public UpdatePhase Phase;
        public bool Enabled=true;
        public bool Paused;

        public LiveLimbIKRuntime(Func<string,Transform> find)
        {
            Limbs[0] = CharacterRig.BindLimb(find("Wrist_L"), find("Wrist_L_Pole"), find("Wrist_L_Target"));
            Limbs[1] = CharacterRig.BindLimb(find("Wrist_R"), find("Wrist_R_Pole"), find("Wrist_R_Target"));
            Limbs[2] = CharacterRig.BindLeftAnkle(find);
            Limbs[3] = CharacterRig.BindRightAnkle(find);
        }

        public void RecalcJointDistance(){foreach(var limb in Limbs)limb.RecalcJointDistance();}
        public void ResetTargets()
        {
            // GallopLimbIK.ResetTargetTransform 0x51b2700, called by
            // LiveModelController.ResetIKTargetTransform on a changed motion key.
            foreach(var limb in Limbs)
            {
                var target=limb.TargetTransform;
                target.localPosition=Vector3.zero;
                target.localRotation=Quaternion.identity;
                target.localScale=Vector3.one;
            }
        }
        public void Tick(UpdatePhase phase)
        {
            // The registry gates IsEnable. Original phase callbacks do not
            // suppress this solver merely because OnPause stored a flag.
            if(!Enabled||phase!=Phase)return;
            Collision?.UpdatePosture();
            foreach(var limb in Limbs)limb.Solve(Collision);
        }
    }

    // Loaded LiveModelController's foot-node/GallopLimbIK/LiveIK initialization.
    // Strategy updates and native component-registry scheduling remain separate.
    public sealed partial class LiveModelIKRuntime
    {
        public readonly Dictionary<string,Transform> NodeCache;
        public readonly Transform[] CreatedFootNodes;
        public readonly LiveLimbIKRuntime Limb;
        public readonly float InitialHeightRate;
        public readonly bool HasIKCollision;
        public int Type { get; private set; }
        public readonly Transform Position;
        readonly Func<float> _totalScaleProvider;
        public float TotalScale=>_totalScaleProvider();

        public LiveModelIKRuntime(Transform position,Dictionary<string,Transform> cache,
            IKCollisionData body,IKCollisionData head,float totalScale,float bodyScale,Func<float> totalScaleProvider=null)
        {
            Position=position;_totalScaleProvider=totalScaleProvider??(()=>totalScale);
            NodeCache=cache;CreatedFootNodes=AddFootNodes(position,cache);
            Transform Find(string name)=>cache.TryGetValue(name,out var node)?node:null;
            Limb=new LiveLimbIKRuntime(Find);
            Limb.Phase=LiveLimbIKRuntime.UpdatePhase.PreLateUpdateIK1;
            Limb.Enabled=false;
            InitialHeightRate=GetHeightRate(totalScale);
            var collision=LiveIKCollisionRuntime.Create(body,head,totalScale,bodyScale,IKCollisionData.Parameter.Scene.Live,Find);
            if(collision!=null)Limb.Collision=collision;
            HasIKCollision=Limb.Collision!=null;
        }

        public static float GetHeightRate(float totalScale) => CharacterRig.GetHeightRate(totalScale);

        public static Transform[] AddFootNodes(Transform parent, IDictionary<string, Transform> cache) =>
            CharacterRig.AddFootNodes(parent, cache);
    }
}
