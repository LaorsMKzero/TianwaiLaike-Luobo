// Explicit common-size bridge v1.
using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace TWLK
{
    public enum TWLK_RailChoice { Native, Rail1, Rail5, Rail2, Rail4 }
    public enum TWLK_AdjustableAttachment { Sight, Grip, Laser, Muzzle, Knife, SideLaser }

    public sealed class TWLK_AttachmentVisualAdjustment : IExposable
    {
        public int sightX, sightY, gripX, gripY, laserX, laserY, muzzleX, muzzleY;
        public int sideLaserX, sideLaserY, sideLaserRailX, sideLaserRailY;
        public TWLK_RailChoice sideLaserRail;
        public int knifeX, knifeY, knifeRailX, knifeRailY;
        public TWLK_RailChoice knifeRail;
        public TWLK_RailChoice sightRail, gripRail, laserRail, muzzleRail;
        public int sightRailX, sightRailY, gripRailX, gripRailY, laserRailX, laserRailY;
        private int railStateVersion = 1;
        public int revision;
        // Broad persistence guard; local mounting windows no longer constrain player DIY.
        public const int Limit = 4096;

        internal string renderStock;
        public TWLK_AttachmentVisualAdjustment Clone() { var x=new TWLK_AttachmentVisualAdjustment();x.CopyFrom(this);return x; }
        public void CopyFrom(TWLK_AttachmentVisualAdjustment x)
        {
            if(x==null){ResetAll();return;} sideLaserX=x.sideLaserX;sideLaserY=x.sideLaserY;sideLaserRailX=x.sideLaserRailX;sideLaserRailY=x.sideLaserRailY;sideLaserRail=x.sideLaserRail; sightX=x.sightX;sightY=x.sightY;gripX=x.gripX;gripY=x.gripY;
            laserX=x.laserX;laserY=x.laserY;muzzleX=x.muzzleX;muzzleY=x.muzzleY;
            knifeX=x.knifeX;knifeY=x.knifeY;knifeRailX=x.knifeRailX;knifeRailY=x.knifeRailY;knifeRail=x.knifeRail;
            sightRailX=x.sightRailX;sightRailY=x.sightRailY;gripRailX=x.gripRailX;gripRailY=x.gripRailY;laserRailX=x.laserRailX;laserRailY=x.laserRailY;
            sightRail=x.sightRail;gripRail=x.gripRail;laserRail=x.laserRail;muzzleRail=x.muzzleRail;revision++;
        }
        public void MigrateLegacyKnife(){knifeX=laserX;knifeY=laserY;knifeRail=laserRail;knifeRailX=laserRailX;knifeRailY=laserRailY;laserX=laserY=laserRailX=laserRailY=0;laserRail=TWLK_RailChoice.Native;revision++;}
        public void ResetAll(){sideLaserX=sideLaserY=sideLaserRailX=sideLaserRailY=0;sideLaserRail=TWLK_RailChoice.Native;knifeX=knifeY=knifeRailX=knifeRailY=0;knifeRail=TWLK_RailChoice.Native;sightRailX=sightRailY=gripRailX=gripRailY=laserRailX=laserRailY=0;sightX=sightY=gripX=gripY=laserX=laserY=muzzleX=muzzleY=0;sightRail=gripRail=laserRail=muzzleRail=TWLK_RailChoice.Native;revision++;}
        public int X(TWLK_AdjustableAttachment s)=>s==TWLK_AdjustableAttachment.Sight?sightX:s==TWLK_AdjustableAttachment.Grip?gripX:s==TWLK_AdjustableAttachment.Laser?laserX:s==TWLK_AdjustableAttachment.Knife?knifeX:s==TWLK_AdjustableAttachment.SideLaser?sideLaserX:muzzleX;
        public int Y(TWLK_AdjustableAttachment s)=>s==TWLK_AdjustableAttachment.Sight?sightY:s==TWLK_AdjustableAttachment.Grip?gripY:s==TWLK_AdjustableAttachment.Laser?laserY:s==TWLK_AdjustableAttachment.Knife?knifeY:s==TWLK_AdjustableAttachment.SideLaser?sideLaserY:muzzleY;
        public TWLK_RailChoice Rail(TWLK_AdjustableAttachment s)=>s==TWLK_AdjustableAttachment.Sight?sightRail:s==TWLK_AdjustableAttachment.Grip?gripRail:s==TWLK_AdjustableAttachment.Laser?laserRail:s==TWLK_AdjustableAttachment.Knife?knifeRail:s==TWLK_AdjustableAttachment.SideLaser?sideLaserRail:muzzleRail;
        public void Set(TWLK_AdjustableAttachment s,int x,int y){x=Mathf.Clamp(x,-Limit,Limit);y=Mathf.Clamp(y,-Limit,Limit);if(s==TWLK_AdjustableAttachment.Sight){sightX=x;sightY=y;}else if(s==TWLK_AdjustableAttachment.Grip){gripX=x;gripY=y;}else if(s==TWLK_AdjustableAttachment.Laser){laserX=x;laserY=y;}else if(s==TWLK_AdjustableAttachment.Knife){knifeX=x;knifeY=y;}else if(s==TWLK_AdjustableAttachment.SideLaser){sideLaserX=x;sideLaserY=y;}else{muzzleX=x;muzzleY=y;}revision++;}
        public void SetRail(TWLK_AdjustableAttachment s,TWLK_RailChoice r){if(s==TWLK_AdjustableAttachment.Sight)sightRail=r;else if(s==TWLK_AdjustableAttachment.Grip)gripRail=r;else if(s==TWLK_AdjustableAttachment.Laser)laserRail=r;else if(s==TWLK_AdjustableAttachment.Knife)knifeRail=r;else if(s==TWLK_AdjustableAttachment.SideLaser)sideLaserRail=r;else muzzleRail=r;revision++;}
        public void Reset(TWLK_AdjustableAttachment s){SetRailOffset(s,0,0);Set(s,0,0);SetRail(s,TWLK_RailChoice.Native);}
        private string cachedKey;
        private int cachedKeyRevision = -1;
        public string Key
        {
            get
            {
                if (cachedKey == null || cachedKeyRevision != revision)
                { cachedKey = BuildKey(); cachedKeyRevision = revision; }
                return cachedKey;
            }
        }
        private string BuildKey()=>$"{sightX},{sightY},{(int)sightRail}|{gripX},{gripY},{(int)gripRail}|{laserX},{laserY},{(int)laserRail}|{muzzleX},{muzzleY},{(int)muzzleRail}|rails:{sightRailX},{sightRailY},{gripRailX},{gripRailY},{laserRailX},{laserRailY}|knife:{knifeX},{knifeY},{(int)knifeRail},{knifeRailX},{knifeRailY}|sideLaser:{sideLaserX},{sideLaserY},{(int)sideLaserRail},{sideLaserRailX},{sideLaserRailY}";
        public int RailX(TWLK_AdjustableAttachment s) => s == TWLK_AdjustableAttachment.Sight ? sightRailX : s == TWLK_AdjustableAttachment.Grip ? gripRailX : s == TWLK_AdjustableAttachment.Laser ? laserRailX : s == TWLK_AdjustableAttachment.Knife ? knifeRailX : s == TWLK_AdjustableAttachment.SideLaser ? sideLaserRailX : 0;
        public int RailY(TWLK_AdjustableAttachment s) => s == TWLK_AdjustableAttachment.Sight ? sightRailY : s == TWLK_AdjustableAttachment.Grip ? gripRailY : s == TWLK_AdjustableAttachment.Laser ? laserRailY : s == TWLK_AdjustableAttachment.Knife ? knifeRailY : s == TWLK_AdjustableAttachment.SideLaser ? sideLaserRailY : 0;
        public void SetRailOffset(TWLK_AdjustableAttachment s, int x, int y)
        {
            x=Mathf.Clamp(x,-Limit,Limit);y=Mathf.Clamp(y,-Limit,Limit);
            if(s==TWLK_AdjustableAttachment.Sight){sightRailX=x;sightRailY=y;}
            else if(s==TWLK_AdjustableAttachment.Grip){gripRailX=x;gripRailY=y;}
            else if(s==TWLK_AdjustableAttachment.Laser){laserRailX=x;laserRailY=y;}
            else if(s==TWLK_AdjustableAttachment.Knife){knifeRailX=x;knifeRailY=y;}
            else if(s==TWLK_AdjustableAttachment.SideLaser){sideLaserRailX=x;sideLaserRailY=y;}
            revision++;
        }
        // Stored coordinates remain absolute for backwards compatible saves.
        // Moving a rail translates the attached part by exactly the same delta.
        public void MoveRailWithPart(TWLK_AdjustableAttachment slot, int x, int y)
        {
            if (slot == TWLK_AdjustableAttachment.Muzzle) return;
            int oldX = RailX(slot), oldY = RailY(slot);
            int dx = Mathf.Clamp(x - oldX, Math.Max(-Limit - oldX, -Limit - X(slot)),
                Math.Min(Limit - oldX, Limit - X(slot)));
            int dy = Mathf.Clamp(y - oldY, Math.Max(-Limit - oldY, -Limit - Y(slot)),
                Math.Min(Limit - oldY, Limit - Y(slot)));
            SetRailOffset(slot, oldX + dx, oldY + dy);
            Set(slot, X(slot) + dx, Y(slot) + dy);
        }
        internal TWLK_RailChoice EffectiveRail(string profile,TWLK_AdjustableAttachment slot,string barrel=null,string special=null){var rail=Rail(slot);return TWLK_AttachmentRailMetadata.Allowed(profile,slot,rail,barrel,special)?rail:TWLK_AttachmentRailMetadata.Default(profile,slot,barrel,special);}
        internal int EffectiveX(string profile,TWLK_AdjustableAttachment slot,string barrel=null,string special=null)=>X(slot)+TWLK_RailSeatingCorrections.Shift(profile,slot,barrel,EffectiveRail(profile,slot,barrel,special)).x;
        internal int EffectiveY(string profile,TWLK_AdjustableAttachment slot,string barrel=null,string special=null){var rail=EffectiveRail(profile,slot,barrel,special);return Y(slot)+TWLK_AttachmentRailMetadata.AutoY(profile,slot,rail,barrel,special);}
        public void ExposeData()
        {
            Scribe_Values.Look(ref railStateVersion,"railStateVersion",0);
            Scribe_Values.Look(ref sideLaserX,"sideLaserX");Scribe_Values.Look(ref sideLaserY,"sideLaserY");Scribe_Values.Look(ref sideLaserRailX,"sideLaserRailX");Scribe_Values.Look(ref sideLaserRailY,"sideLaserRailY");Scribe_Values.Look(ref sideLaserRail,"sideLaserRail");
            Scribe_Values.Look(ref knifeX,"knifeX");Scribe_Values.Look(ref knifeY,"knifeY");Scribe_Values.Look(ref knifeRailX,"knifeRailX");Scribe_Values.Look(ref knifeRailY,"knifeRailY");Scribe_Values.Look(ref knifeRail,"knifeRail");
            Scribe_Values.Look(ref sightRailX,"sightRailX");Scribe_Values.Look(ref sightRailY,"sightRailY");
            Scribe_Values.Look(ref gripRailX,"gripRailX");Scribe_Values.Look(ref gripRailY,"gripRailY");
            Scribe_Values.Look(ref laserRailX,"laserRailX");Scribe_Values.Look(ref laserRailY,"laserRailY");
            Scribe_Values.Look(ref sightX,"sightX");Scribe_Values.Look(ref sightY,"sightY");Scribe_Values.Look(ref gripX,"gripX");Scribe_Values.Look(ref gripY,"gripY");
            Scribe_Values.Look(ref laserX,"laserX");Scribe_Values.Look(ref laserY,"laserY");Scribe_Values.Look(ref muzzleX,"muzzleX");Scribe_Values.Look(ref muzzleY,"muzzleY");
            Scribe_Values.Look(ref sightRail,"sightRail");Scribe_Values.Look(ref gripRail,"gripRail");Scribe_Values.Look(ref laserRail,"laserRail");Scribe_Values.Look(ref muzzleRail,"muzzleRail");
            if(Scribe.mode==LoadSaveMode.PostLoadInit){
                Set(TWLK_AdjustableAttachment.SideLaser,sideLaserX,sideLaserY);SetRailOffset(TWLK_AdjustableAttachment.SideLaser,sideLaserRailX,sideLaserRailY);
                Set(TWLK_AdjustableAttachment.Knife,knifeX,knifeY);SetRailOffset(TWLK_AdjustableAttachment.Knife,knifeRailX,knifeRailY);
                if(railStateVersion==0){sightRailX=sightX;gripRailX=gripX;laserRailX=laserX;railStateVersion=1;}
                SetRailOffset(TWLK_AdjustableAttachment.Sight,sightRailX,sightRailY);SetRailOffset(TWLK_AdjustableAttachment.Grip,gripRailX,gripRailY);SetRailOffset(TWLK_AdjustableAttachment.Laser,laserRailX,laserRailY);
sightX=Mathf.Clamp(sightX,-Limit,Limit);sightY=Mathf.Clamp(sightY,-Limit,Limit);gripX=Mathf.Clamp(gripX,-Limit,Limit);gripY=Mathf.Clamp(gripY,-Limit,Limit);laserX=Mathf.Clamp(laserX,-Limit,Limit);laserY=Mathf.Clamp(laserY,-Limit,Limit);muzzleX=Mathf.Clamp(muzzleX,-Limit,Limit);muzzleY=Mathf.Clamp(muzzleY,-Limit,Limit);revision++;}
        }
    }

    internal static class TWLK_AttachmentRailRules
    {
        internal static bool Allowed(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,string barrel=null,string special=null)
        {
            if(TWLK_ExtensionRegistry.SlotDisabled(profile,slot,barrel))return false;
            if(slot==TWLK_AdjustableAttachment.Muzzle)return rail==TWLK_RailChoice.Native;
            return TWLK_AttachmentRailMetadata.Allowed(profile,slot,rail,barrel,special);
        }
        internal static void AutoFit(string profile,TWLK_AdjustableAttachment slot,TWLK_AttachmentVisualAdjustment state,string barrel=null,string special=null){state.Set(slot,state.X(slot),0);}
    }

    // Generated art metadata extends this partial class. Safe defaults preserve
    // native placement and never infer mechanical seating from alpha contact.
    internal static partial class TWLK_AttachmentRailMetadata
    {
        internal sealed class Mount { internal bool native;internal string allowed="Native";internal TWLK_RailChoice defaultRail=TWLK_RailChoice.Native;internal int fitNative,fit1,fit5,fit2,fit4,railX,railY,railWidth,minX=-128,maxX=128,minY=-128,maxY=128;internal bool flip;internal uint allowedMask=1u;internal readonly System.Collections.Generic.Dictionary<TWLK_RailChoice,Vector4> geometry=new System.Collections.Generic.Dictionary<TWLK_RailChoice,Vector4>(); }
        // Lookup key without per-call string concatenation; this table is queried
        // from every attachment composite and every adjustment-window frame.
        private readonly struct LookupKey : IEquatable<LookupKey>
        {
            private readonly string profile;private readonly string kind;private readonly TWLK_AdjustableAttachment slot;private readonly bool side;
            internal LookupKey(string profile,TWLK_AdjustableAttachment slot,string kind,bool side){this.profile=profile;this.slot=slot;this.kind=kind;this.side=side;}
            public bool Equals(LookupKey other)=>slot==other.slot&&side==other.side&&profile==other.profile&&kind==other.kind;
            public override bool Equals(object obj)=>obj is LookupKey other&&Equals(other);
            public override int GetHashCode()=>((profile.GetHashCode()*397^kind.GetHashCode())*397^(int)slot)*31^(side?1:0);
        }
        static readonly System.Collections.Generic.Dictionary<LookupKey,Mount> Data=new System.Collections.Generic.Dictionary<LookupKey,Mount>();
        static TWLK_AttachmentRailMetadata(){RegisterGenerated();}
        static partial void RegisterGenerated();
        private static uint MaskFor(string allowed)
        {
            if(allowed.NullOrEmpty())return 0;
            uint mask=0;
            string[] parts=allowed.Split('|');
            for(int i=0;i<parts.Length;i++)
                switch(parts[i])
                {
                    case "Native":mask|=1u<<(int)TWLK_RailChoice.Native;break;
                    case "Rail1":mask|=1u<<(int)TWLK_RailChoice.Rail1;break;
                    case "Rail5":mask|=1u<<(int)TWLK_RailChoice.Rail5;break;
                    case "Rail2":mask|=1u<<(int)TWLK_RailChoice.Rail2;break;
                    case "Rail4":mask|=1u<<(int)TWLK_RailChoice.Rail4;break;
                }
            return mask;
        }
        internal static void Register(string profile,TWLK_AdjustableAttachment slot,string barrelKind,bool side,bool native,string allowed,TWLK_RailChoice defaultRail,int fitNative=0,int fit1=0,int fit5=0,int fit2=0,int fit4=0,int railX=0,int railY=0,int railWidth=0,int minX=-128,int maxX=128,int minY=-128,int maxY=128,bool flip=false)=>Data[new LookupKey(profile,slot,barrelKind,side)]=new Mount{native=native,allowed=allowed,allowedMask=MaskFor(allowed),defaultRail=defaultRail,fitNative=fitNative,fit1=fit1,fit5=fit5,fit2=fit2,fit4=fit4,railX=railX,railY=railY,railWidth=railWidth,minX=minX,maxX=maxX,minY=minY,maxY=maxY,flip=flip};
        internal static void RailGeometry(string profile,TWLK_AdjustableAttachment slot,string barrelKind,bool side,TWLK_RailChoice rail,int left,int top,int width,int height){if(Data.TryGetValue(new LookupKey(profile,slot,barrelKind,side),out var m))m.geometry[rail]=new Vector4(left,top,width,height);}
        static Mount Get(string profile,TWLK_AdjustableAttachment slot,string barrel,string special)
        {
            string selected = slot == TWLK_AdjustableAttachment.SideLaser ? TWLK_TacticalAttachments.Secondary(special) ?? special
                : slot == TWLK_AdjustableAttachment.Laser ? TWLK_TacticalAttachments.Primary(special) : special;
            bool side = slot == TWLK_AdjustableAttachment.SideLaser || slot == TWLK_AdjustableAttachment.Knife
                || slot == TWLK_AdjustableAttachment.Laser && TWLK_CommonParts.IsSideLaser(selected);
            var actualSlot = slot == TWLK_AdjustableAttachment.Laser && side ? TWLK_AdjustableAttachment.SideLaser : slot;
            if(TWLK_ExtensionRegistry.SlotDisabled(profile,actualSlot,barrel))return null;
            var replacement = TWLK_ExtensionRegistry.BarrelMount(profile,actualSlot,barrel,side);
            if(replacement!=null)return replacement;
            return LegacyMount(profile,slot,barrel,special);
        }
        // Bypasses per-Barrel overrides, including when computing their relative station shift.
        internal static Mount LegacyMount(string profile,TWLK_AdjustableAttachment slot,string barrel,string special)
        {
            if(slot==TWLK_AdjustableAttachment.SideLaser){slot=TWLK_AdjustableAttachment.Laser;special=TWLK_TacticalAttachments.Secondary(special)??special;}
            else if(slot==TWLK_AdjustableAttachment.Laser)special=TWLK_TacticalAttachments.Primary(special);
            if(slot==TWLK_AdjustableAttachment.Knife){slot=TWLK_AdjustableAttachment.Laser;special=TWLK_RailKnifeMounts.DefName;}
            bool side=slot==TWLK_AdjustableAttachment.Laser&&TWLK_CommonParts.IsSideLaser(special);
            string kind=TWLK_MuzzleAttachments.BarrelKind(barrel);
            var mount=TWLK_ExtensionRegistry.Mount(profile,slot,kind,side);
            if(mount==null && !Data.TryGetValue(new LookupKey(profile,slot,kind,side),out mount))
                Data.TryGetValue(new LookupKey(profile,slot,"*",side),out mount);
            return slot==TWLK_AdjustableAttachment.Laser ? TWLK_RailKnifeMounts.For(profile,kind,special,mount) : mount;
        }
        internal static bool HasNative(string profile,TWLK_AdjustableAttachment slot,string barrel=null,string special=null)=>Get(profile,slot,barrel,special)?.native==true;
        internal static bool Allowed(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,string barrel=null,string special=null)
        {
            var mount=Get(profile,slot,barrel,special);
            if(mount==null || (uint)rail>(uint)TWLK_RailChoice.Rail4)return false;
            bool side=slot==TWLK_AdjustableAttachment.SideLaser || slot==TWLK_AdjustableAttachment.Knife
                || slot==TWLK_AdjustableAttachment.Laser && TWLK_CommonParts.IsSideLaser(TWLK_TacticalAttachments.Primary(special));
            // A native mounting face is already drawn in the weapon. Ordinary
            // adapters cannot be stacked over it; Rail5 remains an explicit riser.
            if(mount.native)return rail==TWLK_RailChoice.Native
                || !side && rail==TWLK_RailChoice.Rail5 && (mount.allowedMask&(1u<<(int)rail))!=0;
            if(side)return rail==TWLK_RailChoice.Rail2 && (mount.allowedMask&(1u<<(int)rail))!=0;
            return rail!=TWLK_RailChoice.Native && rail!=TWLK_RailChoice.Rail2
                && (mount.allowedMask&(1u<<(int)rail))!=0;
        }
        internal static TWLK_RailChoice Default(string profile,TWLK_AdjustableAttachment slot,string barrel=null,string special=null)
        {
            var mount=Get(profile,slot,barrel,special);
            if(mount==null || mount.native)return TWLK_RailChoice.Native;
            if(Allowed(profile,slot,mount.defaultRail,barrel,special))return mount.defaultRail;
            // Obsolete saved choices fall back through this same policy without
            // modifying the player's saved attachment or rail offsets.
            if(Allowed(profile,slot,TWLK_RailChoice.Rail2,barrel,special))return TWLK_RailChoice.Rail2;
            if(Allowed(profile,slot,TWLK_RailChoice.Rail4,barrel,special))return TWLK_RailChoice.Rail4;
            if(Allowed(profile,slot,TWLK_RailChoice.Rail1,barrel,special))return TWLK_RailChoice.Rail1;
            if(Allowed(profile,slot,TWLK_RailChoice.Rail5,barrel,special))return TWLK_RailChoice.Rail5;
            throw new InvalidOperationException("Mount has no legal rail: "+profile+"/"+slot+"/"+barrel);
        }
        internal static bool Placement(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,string barrel,string special,out int x,out int y,out int width,out int height,out bool flip){var m=Get(profile,slot,barrel,special);flip=m?.flip??false;if(m!=null&&m.geometry.TryGetValue(rail,out var g)){x=(int)g.x;y=(int)g.y;if(profile==TWLK_WeaponAttachmentProfiles.BattleRifle&&slot==TWLK_AdjustableAttachment.Laser&&!TWLK_CommonParts.IsSideLaser(special)&&barrel==TWLK_BattleRifleAttachmentUtility.LongBarrelDefName)y--;width=(int)g.z;height=(int)g.w;var shift=TWLK_RailSeatingCorrections.Shift(profile,slot,barrel,rail);x+=shift.x;y+=shift.y;if(!TWLK_CommonAttachmentWorldSize.Rail(profile,barrel,slot,rail,special,ref x,ref y,ref width,ref height))TWLK_RailSeatingCorrections.Geometry(profile,slot,rail,ref x,ref y,ref width,ref height);return width>0&&height>0;}x=m==null?0:m.railX-m.railWidth/2;y=m?.railY??0;width=m?.railWidth??0;height=0;return false;}
        internal static int AutoY(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,string barrel=null,string special=null){var x=Get(profile,slot,barrel,special);if(x==null)return 0;int rise=x.geometry.TryGetValue(rail,out var g)?(int)g.w-Mathf.RoundToInt(g.w*TWLK_RailSeatingCorrections.SupportScale(profile,slot,rail)):0;return rise+(rail==TWLK_RailChoice.Rail1?x.fit1:rail==TWLK_RailChoice.Rail5?x.fit5:rail==TWLK_RailChoice.Rail2?x.fit2:rail==TWLK_RailChoice.Rail4?x.fit4:x.fitNative)+TWLK_RailSeatingCorrections.Shift(profile,slot,barrel,rail).y;}
        internal static void Clamp(string profile,TWLK_AdjustableAttachment slot,string barrel,string special,ref int x,ref int y){x=Mathf.Clamp(x,-TWLK_AttachmentVisualAdjustment.Limit,TWLK_AttachmentVisualAdjustment.Limit);y=Mathf.Clamp(y,-TWLK_AttachmentVisualAdjustment.Limit,TWLK_AttachmentVisualAdjustment.Limit);}
    }

    internal static class TWLK_RailCompositor
    {
        internal static void Composite(Color32[] target,int canvasWidth,int canvasHeight,string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,string barrel=null,string special=null,int rightPixels=0,int downPixels=0)
        {
            if (TWLK_AttachmentDragPreview.CaptureRail(profile,slot,rail,barrel,special,canvasHeight,rightPixels,downPixels)) return;
            // Native side rails are part of the weapon art. Even a stale explicit
            // adapter choice must never draw a second rail over them.
            if(slot==TWLK_AdjustableAttachment.Laser&&TWLK_CommonParts.IsSideLaser(special)&&TWLK_AttachmentRailMetadata.HasNative(profile,slot,barrel,special))return;
            if(rail==TWLK_RailChoice.Native||!TWLK_AttachmentRailMetadata.Placement(profile,slot,rail,barrel,special,out int left,out int top,out int width,out int height,out bool flip)||width<=0)return;
            string file=rail==TWLK_RailChoice.Rail1?"rail1":rail==TWLK_RailChoice.Rail5?"rail5":rail==TWLK_RailChoice.Rail2?"rail2":"rail4";
            TWLK_SourceImage source=TWLK_BattleRifleAttachmentGraphics.TextureFor("CommonRails20260920",file);if(source==null)return;
            int scale=TWLK_AttachmentResolution.Scale;left*=scale;top*=scale;width*=scale;height*=scale;rightPixels*=scale;downPixels*=scale;
            left+=rightPixels;top+=downPixels;int sourceWidth=source.width,sourceHeight=source.height;var src=TWLK_AttachmentPixels.For(source);int bottom=canvasHeight-top-height;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                int tx=left+x,ty=bottom+y;if(tx<0||tx>=canvasWidth||ty<0||ty>=canvasHeight)continue;
                int sx=Mathf.Clamp(Mathf.FloorToInt(x*sourceWidth/(float)width),0,sourceWidth-1),sy=Mathf.Clamp(Mathf.FloorToInt(y*sourceHeight/(float)height),0,sourceHeight-1);if(flip)sy=sourceHeight-1-sy;Color32 s=src.At(sx,sy);if(s.a==0)continue;int i=ty*canvasWidth+tx;Color32 d=target[i];if(s.a==255||d.a==0){target[i]=s;continue;}float a=s.a/255f,b=(1-a)*d.a/255f,t=a+b;target[i]=new Color32((byte)((s.r*a+d.r*b)/t),(byte)((s.g*a+d.g*b)/t),(byte)((s.b*a+d.b*b)/t),(byte)(t*255));
            }
        }
    }
}
