using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace TWLK
{
    // Candidate only. Measured contacts never resize pixels or edit saved state.
    internal static partial class TWLK_AuthorWeaponContacts
    {
        internal sealed class Part
        {
            internal readonly string SourceId;
            internal readonly int SourceWidth, SourceHeight;
            internal readonly Vector2 PaintContact;
            internal Part(string sourceId, int width, int height, Vector2 paintContact)
            { SourceId=sourceId;SourceWidth=width;SourceHeight=height;PaintContact=paintContact; }
        }
        internal sealed class Bolt
        {
            internal readonly Vector2 PaintContact, RailContact;
            internal Bolt(Vector2 paintContact, Vector2 railContact)
            { PaintContact=paintContact;RailContact=railContact; }
        }
        internal sealed class Contact
        {
            internal readonly Part Part;
            internal readonly Vector2 RailContact;
            internal readonly int Left, Top, Width, Height;
            internal readonly bool Flip;
            internal readonly Bolt[] Bolts;
            internal Contact(Part part, Vector2 railContact, int left, int top, int width, int height,
                bool flip, Bolt[] bolts)
            { Part=part;RailContact=railContact;Left=left;Top=top;Width=width;Height=height;Flip=flip;Bolts=bolts; }
        }
        readonly struct Key : IEquatable<Key>
        {
            readonly string profile, barrel, part;
            readonly TWLK_AdjustableAttachment physical;
            readonly TWLK_RailChoice rail;
            internal Key(string profile, string barrel, TWLK_AdjustableAttachment physical, TWLK_RailChoice rail, string part)
            { this.profile=profile;this.barrel=barrel;this.physical=physical;this.rail=rail;this.part=part; }
            public bool Equals(Key other)=>profile==other.profile&&barrel==other.barrel&&physical==other.physical&&rail==other.rail&&part==other.part;
            public override bool Equals(object obj)=>obj is Key other&&Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash=profile?.GetHashCode()??0;
                    hash=hash*397^(barrel?.GetHashCode()??0);
                    hash=hash*397^(int)physical;
                    hash=hash*397^(int)rail;
                    return hash*397^(part?.GetHashCode()??0);
                }
            }
        }
        // The paint frame uses bottom-left sampled coordinates, like Layer.
        // It is distinct from Layer's alpha crop and follows every real transform.
        sealed class PaintFrame
        {
            internal readonly string SourceId;
            internal readonly int SourceWidth, SourceHeight;
            internal readonly float Left, Bottom, Width, Height;
            internal readonly bool Mirror, Canonical;
            internal PaintFrame(string id, int width, int height, float left, float bottom,
                float paintWidth, float paintHeight, bool mirror, bool canonical=false)
            { SourceId=id;SourceWidth=width;SourceHeight=height;Left=left;Bottom=bottom;
                Width=paintWidth;Height=paintHeight;Mirror=mirror;Canonical=canonical; }
        }
        static readonly Dictionary<Key,Contact> Contacts=new Dictionary<Key,Contact>();
        static readonly ConditionalWeakTable<TWLK_AttachmentPixels.Layer,PaintFrame> PaintFrames=
            new ConditionalWeakTable<TWLK_AttachmentPixels.Layer,PaintFrame>();
        static readonly object FrameGate=new object();
        static TWLK_AuthorWeaponContacts(){RegisterGenerated();}
        static partial void RegisterGenerated();
        static void Add(string profile, string barrel, TWLK_AdjustableAttachment physical,
            TWLK_RailChoice rail, string partId, Part part, float x, float y, int left, int top,
            int width, int height, bool flip, Bolt[] bolts=null)
        { Contacts.Add(new Key(profile,barrel,physical,rail,partId),new Contact(part,new Vector2(x,y),left,top,width,height,flip,bolts)); }

        internal static bool Target(string profile)=>profile=="MilitiaRifle2"||profile=="FreedomAdvancedPDW";
        internal static bool TargetSource(string path)
        {
            if(string.IsNullOrEmpty(path))return false;
            string key=path.Replace('\\','/');
            if(Source9A47(key))return true;
            return key.IndexOf("/MilitiaRifle2/",StringComparison.OrdinalIgnoreCase)>=0||
                key.IndexOf("/FreedomAdvancedPDW/",StringComparison.OrdinalIgnoreCase)>=0||
                key.EndsWith("/RailKnife20261016/MilitiaRifle2.png",StringComparison.OrdinalIgnoreCase)||
                key.EndsWith("/RailKnife20261016/FreedomAdvancedPDW.png",StringComparison.OrdinalIgnoreCase);
        }
        static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        static void Remember(TWLK_AttachmentPixels.Layer layer, PaintFrame frame)
        {
            if(layer==null||frame==null)return;
            lock(FrameGate)
            {
                // Layers are immutable. Seeing the same Layer again must not
                // replace a frame captured earlier in its loading chain.
                if(!PaintFrames.TryGetValue(layer,out _))PaintFrames.Add(layer,frame);
            }
        }
        internal static void RegisterPaint(TWLK_SourceImage source, string id, int sourceWidth, int sourceHeight,
            float left, float bottom, float width, float height, bool mirror, bool canonical=false)
        {
            if(source?.Layer==null||string.IsNullOrEmpty(id)||sourceWidth<=0||sourceHeight<=0||
                !Finite(left)||!Finite(bottom)||!Finite(width)||!Finite(height)||width<=0||height<=0)return;
            // canonical is set only by the full-PNG sampler, never inferred from Enabled or Layer bounds.
            Remember(source.Layer,new PaintFrame(id,sourceWidth,sourceHeight,left,bottom,width,height,mirror,canonical));
        }
        // The factor/anchor/translation must be the values used for the pixels.
        // No inference from cropped Width/Height and no rounded-frame fitting.
        internal static void TransformPaint(TWLK_SourceImage before, TWLK_SourceImage after, float factor,
            float anchorX=0f, float anchorY=0f, float right=0f, float up=0f)
        {
            if(before?.Layer==null||after?.Layer==null||ReferenceEquals(before.Layer,after.Layer)||
                PaintFrames.TryGetValue(after.Layer,out _)||!Finite(factor)||factor<=0f||
                !PaintFrames.TryGetValue(before.Layer,out var frame))return;
            Remember(after.Layer,new PaintFrame(frame.SourceId,frame.SourceWidth,frame.SourceHeight,
                anchorX+(frame.Left-anchorX)*factor+right,anchorY+(frame.Bottom-anchorY)*factor+up,
                frame.Width*factor,frame.Height*factor,frame.Mirror,frame.Canonical));
        }
        internal static void EnsureNativePaint(TWLK_SourceImage source)
        {
            if(source?.Layer==null||source.NativeResolution?.Layer==null||
                !PaintFrames.TryGetValue(source.Layer,out _))return;
            var native=source.NativeResolution;
            TransformPaint(source,native,native.PixelResolution/(float)Math.Max(1,source.PixelResolution));
        }
        static Vector2 PaintPoint(PaintFrame frame, Vector2 point)=>new Vector2(
            frame.Left+(frame.Mirror?1f-point.x:point.x)*frame.Width,
            frame.Bottom+(1f-point.y)*frame.Height);

        internal static bool TryPlace(TWLK_AttachmentDragPreview.Capture c, string id,
            TWLK_AdjustableAttachment slot, TWLK_SourceImage source, ref int right, ref int down)
        {
            if(c==null||c.State==null||(!Target(c.Profile)&&!Target9A47(c.Profile,c.Barrel))||string.IsNullOrEmpty(c.Barrel)||
                string.IsNullOrEmpty(id)||source?.Layer==null||source.Layer.Width<=0||source.Layer.Height<=0)return false;
            var physical=slot==TWLK_AdjustableAttachment.Laser&&TWLK_CommonParts.IsSideLaser(id)
                ?TWLK_AdjustableAttachment.SideLaser:slot;
            string special=physical==TWLK_AdjustableAttachment.Knife?TWLK_RailKnifeMounts.DefName:
                physical==TWLK_AdjustableAttachment.SideLaser?id:c.Special;
            var rail=c.State.EffectiveRail(c.Profile,slot,c.Barrel,special);
            if(!Contacts.TryGetValue(new Key(c.Profile,c.Barrel,physical,rail,id),out var contact)||
                !PaintFrames.TryGetValue(source.Layer,out var frame)||frame.SourceId!=contact.Part.SourceId||
                frame.SourceWidth!=contact.Part.SourceWidth||frame.SourceHeight!=contact.Part.SourceHeight)return false;
            if(!TWLK_AttachmentRailMetadata.Placement(c.Profile,slot,rail,c.Barrel,special,
                out int rx,out int ry,out int rw,out int rh,out bool flip)||
                rx!=contact.Left||ry!=contact.Top||rw!=contact.Width||rh!=contact.Height||flip!=contact.Flip)return false;
            int q=TWLK_AttachmentResolution.Scale;
            if(source.PixelResolution!=q||c.Height<=0)return false;
            if(!Valid9A47Paint(c,id,frame,q))return false;
            var point=PaintPoint(frame,contact.Part.PaintContact);
            float targetX=(rx+rw*contact.RailContact.x)*q,targetTop=(ry+rh*contact.RailContact.y)*q;
            // Both knife bolts must fit the same translation. A changed paint
            // size fails closed; fitting never rotates or stretches the knife.
            if(contact.Bolts!=null)foreach(var bolt in contact.Bolts)
            {
                var boltPoint=PaintPoint(frame,bolt.PaintContact);
                float expectedX=(rx+rw*bolt.RailContact.x)*q-targetX;
                float expectedTop=(ry+rh*bolt.RailContact.y)*q-targetTop;
                if(Math.Abs((boltPoint.x-point.x)-expectedX)>.51f||
                    Math.Abs((point.y-boltPoint.y)-expectedTop)>.51f)return false;
            }
            // Convert the semantic paint point to this exact cropped Layer.
            // FullCanvas can change source.height later, so use Capture.Height.
            var layer=source.Layer;
            float localX=point.x-layer.X,localTop=layer.Y+layer.Height-point.y;
            float originalX=layer.X+localX,originalTop=c.Height-layer.Y-layer.Height+localTop;
            // MoveRailWithPart already puts its delta in saved X/Y. Adding
            // RailX/RailY here would apply that movement a second time.
            right=Mathf.RoundToInt(targetX-originalX)+c.State.X(slot)*q;
            down=Mathf.RoundToInt(targetTop-originalTop)+c.State.Y(slot)*q;
            return true;
        }
    }
}
