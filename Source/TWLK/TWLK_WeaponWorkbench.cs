using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal sealed class TWLK_WorkbenchModel
    {
        internal bool HasStock; internal Window Owner; internal string Profile;internal Thing Weapon;
        internal bool Melee; internal Vector3 StockMeleeStats,InstalledMeleeStats,DraftMeleeStats;
        internal TWLK_AttachmentVisualAdjustment Draft;
        internal TWLK_WeaponStatSnapshot StockStats,InstalledStats,DraftStats;
        internal Func<int,string> Part,InstalledPart,FactoryLabel;
        internal Func<int,Texture2D> CompletePreview;
        internal Func<int,bool> Factory;
        internal Func<int,bool> SlotVisible;
        internal Func<int,bool,string[]> Options;
        internal Action<int,bool,string> Choose;
        internal Action Refresh,ApplyVisual,Apply,Reset,Load,Delete;
        internal Action<string> Save;
        internal Func<TWLK_AdjustableAttachment,TWLK_AttachmentVisualAdjustment,TWLK_AttachmentDragPreview> CreatePreview;
        internal string Cost;internal bool CanApply;internal int Mode;internal float BaseArmorPenetration;
    }

    internal sealed class TWLK_WeaponWorkbench : IDisposable
    {
        readonly TWLK_WorkbenchModel model;
        readonly TWLK_WorkbenchHex hex=new TWLK_WorkbenchHex();
        TWLK_WorkbenchSurface surface=new TWLK_WorkbenchSurface();
        Func<Texture2D,Texture2D> mapped;
        sealed class PreviewEntry { internal string Key;internal TWLK_AttachmentDragPreview Preview;internal TWLK_WorkbenchSurface Surface;internal long Bytes; }
        readonly List<PreviewEntry> previewCache=new List<PreviewEntry>();
        string previewCacheKey;int wantedDensity=1,previewDensity;long cachedBytes;
        const long PreviewBudget=96L*1024*1024;
        TWLK_AttachmentDragPreview preview;
        TWLK_AdjustableAttachment selected;
        bool hasSelection,railTarget,structure=false,compareInstalled=true,side,pickerOpen,saveOpen,onlyUnlocked;
        int pickerSlot=-1,pointerMode,pointerControl,startX,startY;
        string search="",saveName="",identity,observedVisual;int geometryKey=-1;
        string[] optionIds=new string[0];
        int CardCount => model.HasStock ? 8 : 7;
        readonly string[] ids=new string[8],labels=new string[8],slotNames=new string[8];
        readonly Texture2D[] thumbnails=new Texture2D[8];
        readonly Rect[] cards=new Rect[8];
        readonly Vector2[] mounts=new Vector2[8];
        readonly string[] statLabels=new string[8],values=new string[8],pairs=new string[8],deltas=new string[8];
        readonly Color[] statColors=new Color[8];
        readonly float[] numbers=new float[8],baselines=new float[8],cachedValues=new float[8],cachedBaselines=new float[8];
        readonly List<string> changeRows=new List<string>();
        readonly Dictionary<TWLK_AdjustableAttachment,TWLK_AttachmentVisualAdjustment> origins=new Dictionary<TWLK_AdjustableAttachment,TWLK_AttachmentVisualAdjustment>();
        TWLK_AttachmentVisualAdjustment gestureStart;
        Rect stage,image,controls,picker,saveRect,previewCoords;bool hasPreviewCoords;
        Vector2 pan,pointerStart,panStart,scroll,statsScroll,changesScroll,detailScroll;
        readonly int[] categories=new int[8];
        readonly List<int> stockGroups=new List<int>(5);
        readonly Dictionary<string,string> optionLabels=new Dictionary<string,string>(),optionDescriptions=new Dictionary<string,string>();
        string detailId,detailText;float detailWidth,detailHeight;float zoom=1;
        int lastMode=-1;bool lastCompare;TWLK_WeaponStatSnapshot lastStats,lastBaseline;
        internal int PreviewBuilds,PositionCommits;
        readonly TWLK_AdjustableAttachment[] adjustable=(TWLK_AdjustableAttachment[])Enum.GetValues(typeof(TWLK_AdjustableAttachment));
        internal TWLK_WeaponWorkbench(TWLK_WorkbenchModel model)
        {
            this.model=model;mapped=surface.Map;
            bottomOrder=model.HasStock?new[]{7,1,3,6}:new[]{1,3,6};
            for(int i=0;i<6;i++)slotNames[i]=TWLK_Translation.Get("TWLK_AttachmentSlot_"+(TWLK_BattleRifleAttachmentSlot)i);
            if (model.Profile?.StartsWith("TWLK_Field_M1911",StringComparison.Ordinal)==true)
                slotNames[0]=TWLK_Translation.Get("TWLK_AttachmentSlot_Frame");
            slotNames[7]=TWLK_Translation.Get("TWLK_AttachmentSlot_Stock");
            slotNames[3]=TWLK_WorkbenchTheme.Tr("LowerRail");slotNames[4]=TWLK_Translation.Get("TWLK_LaserMount_Top");slotNames[6]=TWLK_Translation.Get("TWLK_LaserMount_Side");
            string[] keys={"Range","ArmorPenetration","RateOfFire","Magazine","Reload","NearAccuracy","MidAccuracy","FarAccuracy"};
            for(int i=0;i<8;i++)statLabels[i]=TWLK_Translation.Get("TWLK_Stats_"+keys[i]);
            if(model.Melee){slotNames[3]=TWLK_Translation.Get("TWLK_Melee_Grip");slotNames[4]=TWLK_Translation.Get("TWLK_Melee_Head");
                for(int i=0;i<3;i++)statLabels[i]=TWLK_Translation.Get(i==0?"TWLK_Melee_ActualDamage":i==1?"TWLK_Melee_ActualInterval":"TWLK_Melee_ActualPenetration");}
        }
        internal void Draw(Rect rect)
        {
            bool enabledBefore=GUI.enabled;
            if(saveOpen&&Event.current.type!=EventType.Repaint)GUI.enabled=false;
            if(pointerMode!=2)model.Refresh();
            if(!statsInitialized&&!model.Melee){model.Mode=TWLK_ModStatsPreview.DefaultStatMode(model.DraftStats,model.Mode);statsInitialized=true;}
            RefreshIdentity();
            if(TWLK_MuzzleAttachments.CanvasSize(model.Profile,out int canvasWidth,out int canvasHeight))wantedDensity=Mathf.Clamp(Mathf.CeilToInt(rect.width*.7f*zoom/Mathf.Max(1,canvasWidth)),1,TWLK_AttachmentResolution.Preview(model.Profile,ids[0]));
            if(preview!=null&&previewDensity!=wantedDensity)InvalidatePreview();EnsurePreview();hex.Draw(rect);
            float margin=24f,header=42f,footer=92f,statsWidth=Mathf.Clamp(rect.width*.24f,295f,350f);
            Rect top=new Rect(rect.x+margin,rect.y+28f,rect.width-2*margin,header);
            stage=new Rect(rect.x+margin,top.yMax+28f,rect.width-2*margin-statsWidth-16f,Mathf.Max(230f,rect.height-132f-footer));
            Rect stats=new Rect(stage.xMax+16f,stage.y,statsWidth,rect.yMax-stage.y-16f);
            DrawHeader(top);DrawStage();DrawStats(stats);
            DrawFooter(new Rect(rect.x+margin,rect.yMax-footer,stage.width,footer-12f));
            if(pickerOpen)DrawPicker();
            GUI.enabled=enabledBefore;if(saveOpen)DrawSave(rect);
        }
        readonly bool[] slotVisible = new bool[8];
        bool ActiveSlot(int index)=>model.Melee?index==3||index==4:model.SlotVisible==null||slotVisible[index];
        int StatCount=>model.Melee?3:8;
        void RefreshIdentity()
        {
            bool changed=false;for(int i=0;i<CardCount;i++){string value=model.Part(i);if(ids[i]!=value){ids[i]=value;changed=true;}}
            if(changed||identity==null)
            {
                identity=string.Join("|",ids);origins.Clear();hasPreviewCoords=false;hasSelection=false;InvalidatePreview();
                for(int i=0;i<CardCount;i++){slotVisible[i]=model.SlotVisible==null||model.SlotVisible(i);RefreshCard(i);}
                cardStructure=structure;cardSide=side;
                changeRows.Clear();for(int i=0;i<CardCount;i++)if(ids[i]!=model.InstalledPart(i))changeRows.Add(CardLabel(i,model.InstalledPart(i))+" → "+CardLabel(i,ids[i]));
                if(pickerOpen&&!ActiveSlot(pickerSlot))pickerOpen=false;
                if(pickerOpen)RefreshOptions();
            }
            else if(cardStructure!=structure)
            {
                for(int i=0;i<CardCount;i++)RefreshCard(i);
                cardStructure=structure;cardSide=side;
            }
            int key=0;foreach(var slot in adjustable)key=key*7+(int)model.Draft.EffectiveRail(model.Profile,slot,ids[0],ids[4]);
            if(key!=geometryKey){geometryKey=key;InvalidatePreview();}
            if(observedVisual!=model.Draft.Key){observedVisual=model.Draft.Key;lastMode=-1;}
        }
        string CardLabel(int card, string id) => card==7 && id==null
            ? TWLK_Translation.Get("TWLK_AttachmentFactory_Stock") : PartLabel(id);

        Texture2D PartThumbnail(int card, string id, out Rect uv)
        {
            if (card==7 && id==null)
                return TWLK_AttachmentThumbnails.FactoryStock(model.Profile,structure,out uv);
            return TWLK_AttachmentThumbnails.ForWorkbench(model.Profile,id,structure,
                model.Melee?null:ids[0],!string.IsNullOrEmpty(ids[2]),out uv);
        }

        string PartLabel(string id)=>string.IsNullOrEmpty(id)?TWLK_WorkbenchTheme.Tr("Empty"):TWLK_WeaponAttachmentProfiles.AttachmentLabel(model.Profile,id);
        void InvalidatePreview()
        {
            if(preview!=null){long bytes=preview.WorkbenchBytes();var item=new PreviewEntry{Key=previewCacheKey,Preview=preview,Surface=surface,Bytes=bytes};previewCache.Add(item);cachedBytes+=bytes;}
            else surface.Dispose();
            preview=null;surface=new TWLK_WorkbenchSurface();mapped=surface.Map;
            while(previewCache.Count>3||cachedBytes>PreviewBudget){var item=previewCache[0];previewCache.RemoveAt(0);cachedBytes-=item.Bytes;item.Surface.Dispose();item.Preview.Dispose();}
        }
        void EnsurePreview()
        {
            if(preview!=null||Event.current.type!=EventType.Repaint)return;
            string key=identity+"|"+geometryKey+"|"+wantedDensity+"|"+(int)selected+"|"+model.Draft.Key;
            for(int i=previewCache.Count-1;i>=0;i--)if(previewCache[i].Key==key){var item=previewCache[i];previewCache.RemoveAt(i);cachedBytes-=item.Bytes;surface.Dispose();preview=item.Preview;preview.Select(selected);surface=item.Surface;mapped=surface.Map;previewCacheKey=key;previewDensity=wantedDensity;if(!hasPreviewCoords){previewCoords=preview.PreviewCoords;hasPreviewCoords=true;}return;}
            previewCacheKey=key;previewDensity=wantedDensity;
            bool priorCapture=TWLK_WorkbenchSurface.Capturing;int priorDensity=TWLK_WorkbenchSurface.CaptureDensity;
            try{TWLK_WorkbenchSurface.Capturing=true;TWLK_WorkbenchSurface.CaptureDensity=wantedDensity;preview=model.CreatePreview(selected,model.Draft);PreviewBuilds++;}
            finally{TWLK_WorkbenchSurface.Capturing=priorCapture;TWLK_WorkbenchSurface.CaptureDensity=priorDensity;}
            if(preview!=null&&!hasPreviewCoords){previewCoords=preview.PreviewCoords;hasPreviewCoords=true;}
        }
        void DrawHeader(Rect r)
        {
            float title=Mathf.Min(380f,r.width*.38f);TWLK_WorkbenchTheme.Border(new Rect(r.x,r.y,title,r.height),TWLK_WorkbenchTheme.Line);
            TWLK_WorkbenchTheme.Label(new Rect(r.x+12,r.y,title-76,r.height),model.Weapon.LabelCap,TWLK_WorkbenchTheme.Ink,18);
            if(TWLK_WorkbenchTheme.Button(new Rect(r.x+title-62,r.y+7,55,r.height-14),TWLK_WorkbenchTheme.Tr("Reset"))){EndPointer(false);model.Reset();identity=null;}
            float x=r.xMax-354;
            if(TWLK_WorkbenchTheme.Button(new Rect(x,r.y,100,r.height),TWLK_Translation.Get("TWLK_Preset_Save"))){saveOpen=true;saveName="";}
            if(TWLK_WorkbenchTheme.Button(new Rect(x+107,r.y,100,r.height),TWLK_Translation.Get("TWLK_Preset_Load"))){origins.Clear();hasSelection=false;model.Load();}
            if(TWLK_WorkbenchTheme.Button(new Rect(x+214,r.y,140,r.height),TWLK_WorkbenchTheme.Tr("Apply"),true,model.CanApply))model.Apply();
        }
        Rect ImageRect()
        {
            if(preview==null)return new Rect();
            float contentW=preview.Width*previewCoords.width,contentH=preview.Height*previewCoords.height;
            float scale=Mathf.Min(stage.width*.91f/Mathf.Max(1,contentW),stage.height*.48f/Mathf.Max(1,contentH))*zoom;
            return new Rect(stage.center.x-contentW*scale/2+pan.x-previewCoords.x*preview.Width*scale,
                stage.y+stage.height*.50f-contentH*scale/2+pan.y-(1-previewCoords.yMax)*preview.Height*scale,preview.Width*scale,preview.Height*scale);
        }
        Rect Project(Rect pixels)=>Dialog_TWLK_AttachmentAdjustment.ProjectRect(image,pixels,preview.Width,preview.Height);
        internal Rect SelectedRect()=>preview==null?new Rect():Project(railTarget?preview.RailRect(model.Draft):preview.PartRect(model.Draft));
        void DrawStage()
        {
            if(Event.current.type==EventType.Repaint)Widgets.DrawBoxSolid(stage,Color.white);
            image=ImageRect();
            if(preview!=null&&Event.current.type==EventType.Repaint)
            {
                if(structure)surface.SetDisplayScale(image.width/Mathf.Max(1,preview.Body.width));
                GUI.BeginGroup(stage);Rect local=image;local.position-=stage.position;var previous=GUI.color;GUI.color=Color.white;
                Func<Texture2D,Texture2D> map=structure?mapped:IdentityTexture;
                Texture2D complete=!structure&&pointerMode!=2&&model.CompletePreview!=null?model.CompletePreview(previewDensity):null;
                if(complete!=null)GUI.DrawTexture(TWLK_VanillaTextureOutline.DrawRect(complete,TWLK_VanillaTextureOutline.CanvasSourceRect(preview.Body,local)),complete);
                else {
                if(preview.PartBehindBody&&preview.Part!=null)GUI.DrawTexture(Dialog_TWLK_AttachmentAdjustment.ProjectRect(local,preview.PartRect(model.Draft),preview.Width,preview.Height),map(preview.Part));
                GUI.DrawTexture(local,map(preview.Body));preview.DrawWorkbenchLayers(local,model.Draft,map);}
                GUI.color=previous;GUI.EndGroup();
            }
            ResolveCards();
            for(int i=0;i<CardCount;i++)if(ActiveSlot(i))DrawSlot(i);
            if(hasSelection&&preview!=null){DrawPositionControls();}
            if(!pickerOpen&&!saveOpen)HandlePointer();
        }
        static Texture2D IdentityTexture(Texture2D texture)=>texture;
        static Vector2 CardPosition(int index)=>index==7?new Vector2(.34f,.90f):index==2?new Vector2(.125f,.10f):index==0?new Vector2(.375f,.10f):index==4?new Vector2(.625f,.10f):index==5?new Vector2(.875f,.10f):index==1?new Vector2(.375f,.90f):index==3?new Vector2(.625f,.90f):new Vector2(.875f,.90f);
        void ResolveCards()
        {
            for(int i=0;i<CardCount;i++)
            {
                if(!ActiveSlot(i)){cards[i]=new Rect();mountValid[i]=false;continue;}
                var pos=model.Melee?new Vector2(i==3?.25f:.75f,.10f):CardPosition(i);float w=Mathf.Clamp(stage.width*.19f,140f,176f),h=110f;
                if(model.HasStock && pos.y>.5f) w=Mathf.Min(w,stage.width*.1875f-6);
                if(Event.current.type==EventType.Repaint&&!ReferenceEquals(thumbnails[i],null)&&thumbnails[i]==null)RefreshCard(i);
                if(cardLabelWidths[i]!=w&&Event.current.type==EventType.Repaint)
                {
                    cardLabelWidths[i]=w;
                    cardLabelHeights[i]=26f;cardText[i]=TWLK_WorkbenchTheme.FitLabel(labels[i],w-14f,13);
                }
                cards[i]=new Rect(stage.x+pos.x*stage.width-w/2,stage.y+pos.y*stage.height-h/2,w,h);
                mountValid[i]=false;
                if(preview==null)continue;
                if(preview.TryWorkbenchAnchor(i==7&&displayedIds[i]==null?"factory-stock":displayedIds[i],i<2||i==7,AdjustableFor(i),model.Draft,out var anchor))
                {
                    mounts[i]=new Vector2(image.x+anchor.x*image.width/preview.Width,image.y+anchor.y*image.height/preview.Height);
                    mountValid[i]=stage.Contains(mounts[i]);
                }
            }
            if(!model.Melee) { ArrangeRow(topOrder, true); ArrangeRow(bottomOrder, false); }
        }
        readonly int[] topOrder = { 2, 0, 4, 5 }, bottomOrder;
        float AnchorOrder(int i) => mountValid[i] ? mounts[i].x : stage.x + CardPosition(i).x * stage.width;
        void ArrangeRow(int[] order, bool top)
        {
            // Match cards and anchors in the same horizontal order. Routes share
            // a common intermediate height, then descend/ascend vertically.
            for(int i=1;i<order.Length;i++)
            {
                int id=order[i],j=i-1;
                while(j>=0 && AnchorOrder(order[j])>AnchorOrder(id)) { order[j+1]=order[j];j--; }
                order[j+1]=id;
            }
            for(int n=0;n<order.Length;n++)
            {
                int i=order[n];if(!ActiveSlot(i))continue;var r=cards[i];
                float column=top ? (n+.5f)/4f : model.HasStock ? .25f+(n+.5f)*.1875f : (n+1.5f)/4f;
                r.x=stage.x+column*stage.width-r.width/2;cards[i]=r;
            }
        }
        float ConnectorBus(bool top)
        {
            float y=top?stage.yMax:stage.y;
            var row=top?topOrder:bottomOrder;
            foreach(int i in row)if(mountValid[i])y=top?Mathf.Min(y,mounts[i].y):Mathf.Max(y,mounts[i].y);
            int first=-1;for(int n=0;n<row.Length;n++)if(ActiveSlot(row[n])){first=row[n];break;}
            if(first<0)return y;
            return top?Mathf.Max(cards[first].yMax+8,y-12):Mathf.Min(cards[first].y-8,y+12);
        }
        TWLK_AdjustableAttachment AdjustableFor(int index)=>index==2?TWLK_AdjustableAttachment.Sight:index==3?TWLK_AdjustableAttachment.Grip:index==5?TWLK_AdjustableAttachment.Muzzle:
            TWLK_RailKnifeMounts.IsKnife(displayedIds[index])?TWLK_AdjustableAttachment.Knife:
            !string.IsNullOrEmpty(displayedIds[index])&&displayedIds[index]==TWLK_TacticalAttachments.Secondary(ids[4])?TWLK_AdjustableAttachment.SideLaser:TWLK_AdjustableAttachment.Laser;
        void DrawSlot(int index)
        {
            Rect r=cards[index];bool active=pickerOpen&&pickerSlot==index;
            if(Event.current.type==EventType.Repaint)
            {
                var p=mounts[index];
                if(mountValid[index])
                {
                    Vector2 start=ConnectorStart(index);
                    Vector2 bend=new Vector2(p.x,ConnectorBus(r.center.y<stage.center.y));
                    Widgets.DrawLine(start,bend,TWLK_WorkbenchTheme.Line,2);
                    Widgets.DrawLine(bend,p,TWLK_WorkbenchTheme.Line,2);
                }
                Widgets.DrawBoxSolid(r,active?new Color(.05f,.11f,.16f,1):TWLK_WorkbenchTheme.Panel);TWLK_WorkbenchTheme.Border(r,TWLK_WorkbenchTheme.Line);
                TWLK_WorkbenchTheme.Label(new Rect(r.x+7,r.y+1,r.width-14,28),slotNames[index],TWLK_WorkbenchTheme.Ink,16);
                Rect name=new Rect(r.x+7,r.yMax-6-cardLabelHeights[index],r.width-14,cardLabelHeights[index]);
                Rect thumbnail=new Rect(r.x+8,r.y+31,r.width-16,Mathf.Max(1f,name.y-r.y-35));
                if(thumbnails[index]!=null)
                {
                    Rect uv=thumbnailContent[index];float width=uv.width*thumbnails[index].width,height=uv.height*thumbnails[index].height;
                    float scale=Mathf.Min(thumbnail.width/width,thumbnail.height/height);
                    Rect fitted=new Rect(thumbnail.center.x-width*scale/2,thumbnail.center.y-height*scale/2,width*scale,height*scale);
                    var old=GUI.color;GUI.color=Color.white;GUI.DrawTextureWithTexCoords(fitted,thumbnails[index],uv,true);GUI.color=old;
                }
                TWLK_WorkbenchTheme.Label(name,cardText[index],TWLK_WorkbenchTheme.Quiet,13);
                if(mountValid[index])Widgets.DrawBoxSolid(new Rect(p.x-3,p.y-3,6,6),new Color(.27f,.40f,.49f,.9f));
            }
            if(Mouse.IsOver(r))TooltipHandler.TipRegion(r,labels[index]);
            if(GUI.enabled&&Widgets.ButtonInvisible(r,true))OpenPicker(index);
        }
        void OpenPicker(int index){if(!ActiveSlot(index))return;EndPointer(false);hasSelection=false;pickerSlot=index;pickerOpen=true;side=index==6;categories[index]=0;search="";scroll=detailScroll=Vector2.zero;detailId=null;RefreshOptions();}
        void RefreshOptions()
        {
            optionIds=TWLK_AttachmentBrowser.OrderForDisplay(model.Options(CardSlot(pickerSlot),side));optionLabels.Clear();optionDescriptions.Clear();
            pickerNames.Clear();pickerNameWidth=-1f;
            stockGroups.Clear();
            foreach(string id in optionIds)
            {
                if(pickerSlot==7)
                {
                    int group=TWLK_StockMount.Group(id);
                    if(!stockGroups.Contains(group))stockGroups.Add(group);
                }
                string key=id??"";
                optionLabels[key]=CardLabel(pickerSlot,id);
                optionDescriptions[key]=pickerSlot==7 && id==null
                    ? TWLK_Translation.Get("TWLK_StockGroup6")
                    : TWLK_WeaponModificationUi.FormatAttachmentDescription(TWLK_WeaponAttachmentProfiles.AttachmentDescription(model.Profile,id));
            }
            stockGroups.Sort();
            detailId=null;scroll=detailScroll=Vector2.zero;
        }
        string OptionLabel(string id)=>optionLabels.TryGetValue(id??"",out var label)?label:PartLabel(id);
        string OptionDescription(string id)=>optionDescriptions.TryGetValue(id??"",out var text)?text:TWLK_WeaponAttachmentProfiles.AttachmentDescription(model.Profile,id);
        void DrawPicker()
        {
            Rect card=cards[pickerSlot];float w=Mathf.Min(490,stage.width-16),h=Mathf.Min(580,stage.height-16);
            picker=new Rect(Mathf.Clamp(card.center.x-w/2,stage.x+8,stage.xMax-w-8),card.center.y<stage.center.y?card.yMax+8:card.y-h-8,w,h);picker.y=Mathf.Clamp(picker.y,stage.y+8,stage.yMax-h-8);
            Widgets.DrawBoxSolid(picker,TWLK_WorkbenchTheme.Panel);TWLK_WorkbenchTheme.Border(picker,new Color(.25f,.36f,.44f));
            TWLK_WorkbenchTheme.Label(new Rect(picker.x+12,picker.y+6,w-100,32),slotNames[pickerSlot],TWLK_WorkbenchTheme.Ink,16);
            if(TWLK_WorkbenchTheme.Button(new Rect(picker.xMax-78,picker.y+6,68,32),TWLK_WorkbenchTheme.Tr("Close"))){pickerOpen=false;return;}
            float y=picker.y+46;
            if(pickerSlot==7 && stockGroups.Count>1)
            {
                float step=(w-16)/stockGroups.Count;
                for(int i=0;i<stockGroups.Count;i++)
                {
                    int group=stockGroups[i];
                    bool active=categories[7]==group;
                    if(TWLK_WorkbenchTheme.Button(new Rect(picker.x+10+i*step,y,step-4,32),
                        TWLK_Translation.Get("TWLK_StockGroup"+group),active))
                    {
                        categories[7]=active?0:group;
                        scroll=Vector2.zero;
                    }
                }
                y+=38;
            }
            if(pickerSlot==2||pickerSlot==5)
            {
                string group=pickerSlot==2?"Sight":"Muzzle";float buttonWidth=(w-32)/4;
                for(int i=0;i<4;i++)if(TWLK_WorkbenchTheme.Button(new Rect(picker.x+10+i*(buttonWidth+4),y,buttonWidth,32),i==0?TWLK_WorkbenchTheme.Tr("AllParts"):TWLK_Translation.Get("TWLK_AttachmentCategory_"+group+(i-1)),categories[pickerSlot]==i)){categories[pickerSlot]=i;scroll=Vector2.zero;}y+=38;
            }
            search=Widgets.TextField(new Rect(picker.x+10,y,w-120,34),search,60);
            if(TWLK_WorkbenchTheme.Button(new Rect(picker.xMax-104,y,94,34),TWLK_WorkbenchTheme.Tr("Unlocked"),onlyUnlocked))onlyUnlocked=!onlyUnlocked;y+=42;
            string current=displayedIds[pickerSlot];
            Rect list=new Rect(picker.x+10,y,w-20,Mathf.Max(60,picker.yMax-y-138));
            int count=0;for(int i=0;i<optionIds.Length;i++)if(ShowOption(optionIds[i]))count++;
            float cellW=(list.width-22)/3,cellH=142;Rect view=new Rect(0,0,list.width-17,Mathf.Max(list.height,Mathf.Ceil(count/3f)*cellH));
            float nameWidth=cellW-15;
            if(Event.current.type==EventType.Repaint&&pickerNameWidth!=nameWidth){pickerNameWidth=nameWidth;pickerNames.Clear();}
            Widgets.BeginScrollView(list,ref scroll,view);int index=0;
            for(int i=0;i<optionIds.Length;i++)
            {
                string id=optionIds[i];if(!ShowOption(id))continue;Rect cell=new Rect(index%3*cellW,index/3*cellH,cellW-5,cellH-6);index++;if(cell.yMax<scroll.y||cell.y>scroll.y+list.height)continue;
                bool allowed=id==null||model.Factory(CardSlot(pickerSlot))||TWLK_ResearchProgression.IsLoadoutPartAvailable(model.Profile,id);
                bool clickable=allowed||id==current;
                if(Event.current.type==EventType.Repaint)
                {
                    Widgets.DrawBoxSolid(cell,id==current?new Color(.07f,.13f,.18f):TWLK_WorkbenchTheme.Background);TWLK_WorkbenchTheme.Border(cell,id==current?new Color(.36f,.48f,.56f):TWLK_WorkbenchTheme.Line);
                    Rect name=new Rect(cell.x+5,cell.yMax-30,cell.width-10,26);
                    Rect picture=new Rect(cell.x+6,cell.y+6,cell.width-12,name.y-cell.y-10);
                    var thumb=PartThumbnail(pickerSlot,id,out var uv);
                    if(thumb!=null)
                    {
                        float width=uv.width*thumb.width,height=uv.height*thumb.height,scale=Mathf.Min(picture.width/width,picture.height/height);
                        Rect fitted=new Rect(picture.center.x-width*scale/2,picture.center.y-height*scale/2,width*scale,height*scale);
                        var old=GUI.color;GUI.color=Color.white;
                        GUI.DrawTextureWithTexCoords(fitted,thumb,uv,true);GUI.color=old;
                    }
                    if(!pickerNames.TryGetValue(id??"",out var text)){text=TWLK_WorkbenchTheme.FitLabel(OptionLabel(id),name.width,13);pickerNames[id??""]=text;}
                    TWLK_WorkbenchTheme.Label(name,text,TWLK_WorkbenchTheme.Ink,13);
                    if(!allowed)TWLK_WorkbenchTheme.Label(new Rect(picture.x,picture.center.y-14,picture.width,28),TWLK_Translation.Get("TWLK_UI_Locked"),new Color(.92f,.34f,.30f,1f),12,TextAnchor.MiddleCenter);
                }
                if(Mouse.IsOver(cell))TooltipHandler.TipRegion(cell,OptionLabel(id)+"\n"+OptionDescription(id)+(allowed?"":"\n"+TWLK_ResearchUnlocks.LockedReason(id)));
                if(GUI.enabled&&clickable&&Widgets.ButtonInvisible(cell,true))ChooseOption(id);
            }
            Widgets.EndScrollView();
            Rect description=new Rect(picker.x+12,picker.yMax-128,w-24,118);float textWidth=description.width-17;
            if(detailId!=current||detailWidth!=textWidth||detailText==null){detailId=current;detailWidth=textWidth;detailText=string.IsNullOrEmpty(current)&&pickerSlot!=7?"":OptionDescription(current);if(!string.IsNullOrEmpty(current)&&!TWLK_ResearchProgression.IsLoadoutPartAvailable(model.Profile,current))detailText+="\n"+TWLK_ResearchUnlocks.LockedReason(current);detailHeight=TWLK_WorkbenchTheme.ParagraphHeight(detailText,textWidth,14);}
            Widgets.BeginScrollView(description,ref detailScroll,new Rect(0,0,textWidth,Mathf.Max(description.height,detailHeight)));
            TWLK_WorkbenchTheme.Paragraph(new Rect(0,0,textWidth,detailHeight),detailText,TWLK_WorkbenchTheme.Ink,14);Widgets.EndScrollView();
            if(GUI.enabled&&Event.current.type==EventType.MouseDown&&!picker.Contains(Event.current.mousePosition)&&!card.Contains(Event.current.mousePosition)){pickerOpen=false;Event.current.Use();}
        }
        bool ShowOption(string id)
        {
            if(pickerSlot==7 && categories[7]!=0 && TWLK_StockMount.Group(id)!=categories[7])return false;
            if(string.IsNullOrEmpty(id))return pickerSlot==7 && (string.IsNullOrEmpty(search)||OptionLabel(id).IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0);
            if(id!=null&&pickerSlot==2&&categories[pickerSlot]>0&&TWLK_AttachmentThumbnails.SightCategory(id)!=categories[pickerSlot]-1)return false;
            if(id!=null&&pickerSlot==5&&categories[pickerSlot]>0&&TWLK_NewMuzzleParts.Category(id)!=categories[pickerSlot]-1)return false;
            return (string.IsNullOrEmpty(search)||OptionLabel(id).IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0)&&(!onlyUnlocked||id==displayedIds[pickerSlot]||TWLK_ResearchProgression.IsLoadoutPartAvailable(model.Profile,id));
        }
        void DrawFooter(Rect r)
        {
            TWLK_WorkbenchTheme.Border(new Rect(r.x,r.y,r.width,1),TWLK_WorkbenchTheme.Line);
            if(changeRows.Count>0){Rect changes=new Rect(r.x,r.y+8,r.width*.46f,r.height-8);float width=changes.width-17;
            Widgets.BeginScrollView(changes,ref changesScroll,new Rect(0,0,width,Mathf.Max(changes.height,changeRows.Count*32)));
            for(int i=0;i<changeRows.Count;i++)TWLK_WorkbenchTheme.Label(new Rect(0,i*32,width,32),changeRows[i],TWLK_WorkbenchTheme.Quiet,14);Widgets.EndScrollView();}
            float x=r.xMax-308;
            if(TWLK_WorkbenchTheme.Button(new Rect(x,r.y+13,60,32),TWLK_WorkbenchTheme.Tr("Structure"),structure))structure=true;
            if(TWLK_WorkbenchTheme.Button(new Rect(x+66,r.y+13,60,32),TWLK_WorkbenchTheme.Tr("Appearance"),!structure))structure=false;
            if(TWLK_WorkbenchTheme.Button(new Rect(x+142,r.y+13,28,32),"−"))zoom=Mathf.Max(.6f,zoom-.2f);
            if(TWLK_WorkbenchTheme.Button(new Rect(x+176,r.y+13,86,32),Mathf.RoundToInt(zoom*100)+"%")){zoom=1;pan=Vector2.zero;}
            if(TWLK_WorkbenchTheme.Button(new Rect(x+268,r.y+13,28,32),"+"))zoom=Mathf.Min(4,zoom+.2f);
            TWLK_WorkbenchTheme.Label(new Rect(r.x+r.width*.5f,r.y+48,r.width*.5f,28),model.Cost,TWLK_WorkbenchTheme.Quiet,13,TextAnchor.MiddleRight);
        }
        void DrawSave(Rect rect)
        {
            Widgets.DrawBoxSolid(rect,new Color(.02f,.04f,.06f,.85f));saveRect=new Rect(rect.center.x-225,rect.center.y-90,450,180);Widgets.DrawBoxSolid(saveRect,TWLK_WorkbenchTheme.Panel);TWLK_WorkbenchTheme.Border(saveRect,TWLK_WorkbenchTheme.Line);
            TWLK_WorkbenchTheme.Label(new Rect(saveRect.x+16,saveRect.y+10,410,36),TWLK_Translation.Get("TWLK_Preset_Save"),TWLK_WorkbenchTheme.Ink,18);
            saveName=Widgets.TextField(new Rect(saveRect.x+16,saveRect.y+54,418,32),saveName,80);
            if(model.Delete!=null&&TWLK_WorkbenchTheme.Button(new Rect(saveRect.x+16,saveRect.y+113,118,32),TWLK_Translation.Get("TWLK_Preset_Delete"))){model.Delete();}
            if(TWLK_WorkbenchTheme.Button(new Rect(saveRect.x+220,saveRect.y+113,98,32),TWLK_WorkbenchTheme.Tr("Close")))saveOpen=false;
            if(TWLK_WorkbenchTheme.Button(new Rect(saveRect.x+328,saveRect.y+113,106,32),TWLK_Translation.Get("TWLK_Preset_Save"),true,!string.IsNullOrWhiteSpace(saveName))){model.Save(saveName);saveOpen=false;}
        }
        void ReadStats(TWLK_WeaponStatSnapshot s,float[] result)
        {
            result[0]=s.range;result[1]=s.armorPenetrationFactor*model.BaseArmorPenetration*100;result[2]=s.rpm;result[3]=s.magazine;result[4]=s.reloadSeconds;
            int mode=TWLK_ModStatsPreview.NormalizeStatMode(s,model.Mode);
            result[5]=(mode==0?s.accAutoNear:mode==1?s.accSemiNear:s.accSupNear)*100;
            result[6]=(mode==0?s.accAutoMid:mode==1?s.accSemiMid:s.accSupMid)*100;
            result[7]=(mode==0?s.accAutoFar:mode==1?s.accSemiFar:s.accSupFar)*100;
        }
        string Format(float v,int i)=>model.Melee?v.ToString("0.##")+(i==1?" s":i==2?"%":""):v.ToString(i==2||i==3?"0":"0.#")+(i==1||i>=5?"%":i==4?" s":"");
        void DrawStats(Rect r)
        {
            Widgets.DrawBoxSolid(r,new Color(.024f,.047f,.075f,.94f));TWLK_WorkbenchTheme.Border(r,TWLK_WorkbenchTheme.Line);
            var baseline=compareInstalled?model.InstalledStats:model.StockStats;
            if(model.Melee){var a=model.DraftMeleeStats;var b=compareInstalled?model.InstalledMeleeStats:model.StockMeleeStats;
                for(int i=0;i<3;i++){numbers[i]=a[i]*(i==2?100:1);baselines[i]=b[i]*(i==2?100:1);}}
            else{ReadStats(model.DraftStats,numbers);ReadStats(baseline,baselines);}
            bool dirty=lastMode!=model.Mode||lastCompare!=compareInstalled;
            for(int i=0;i<StatCount;i++)dirty|=cachedValues[i]!=numbers[i]||cachedBaselines[i]!=baselines[i];
            if(dirty)
            {
                lastMode=model.Mode;lastCompare=compareInstalled;
                for(int i=0;i<StatCount;i++)
                {
                    cachedValues[i]=numbers[i];cachedBaselines[i]=baselines[i];
                    float delta=numbers[i]-baselines[i],pct=i>=5?delta:Mathf.Abs(baselines[i])>.00001f?delta/baselines[i]*100:0;
                    values[i]=Format(numbers[i],i);pairs[i]=Format(baselines[i],i)+" → "+Format(numbers[i],i);deltas[i]=pct.ToString("+0.#;-0.#;0")+"%";
                    statColors[i]=Mathf.Abs(delta)<.00001f?TWLK_WorkbenchTheme.Ink:(model.Melee?i==1?delta<0:delta>0:i==4?delta<0:delta>0)?TWLK_WorkbenchTheme.Good:TWLK_WorkbenchTheme.Bad;
                }
            }
            TWLK_WorkbenchTheme.Label(new Rect(r.x+13,r.y+7,r.width-26,34),TWLK_WorkbenchTheme.Tr("Stats"),TWLK_WorkbenchTheme.Ink,18);
            Rect body=new Rect(r.x+13,r.y+50,r.width-26,Mathf.Max(50,r.height-94));float rowH=Mathf.Max(55,body.height/StatCount),viewWidth=body.width-(rowH*StatCount>body.height+.01f?17:0);
            statsViewport=body;statsContentHeight=rowH*StatCount;
            Widgets.BeginScrollView(body,ref statsScroll,new Rect(0,0,viewWidth,rowH*StatCount));for(int i=0;i<StatCount;i++)
            {
                Rect row=new Rect(0,i*rowH,viewWidth,rowH-3);
                TWLK_WorkbenchTheme.Label(new Rect(row.x,row.y,row.width*.58f,26),statLabels[i],TWLK_WorkbenchTheme.Quiet,14);
                TWLK_WorkbenchTheme.Label(new Rect(row.x+row.width*.52f,row.y,row.width*.48f,26),values[i],statColors[i],15,TextAnchor.MiddleRight);
                TWLK_WorkbenchTheme.Label(new Rect(row.x,row.y+26,row.width*.73f,23),pairs[i],TWLK_WorkbenchTheme.Quiet,12);
                TWLK_WorkbenchTheme.Label(new Rect(row.x+row.width*.73f,row.y+26,row.width*.27f,23),deltas[i],statColors[i],12,TextAnchor.MiddleRight);
                if(Event.current.type==EventType.Repaint)
                {
                    float max=model.Melee?Mathf.Max(i==0?30:i==1?3:100,numbers[i]):i==0?100:i==1?100:i==2?Mathf.Max(1000,numbers[i]):i==3?Mathf.Max(60,numbers[i]):i==4?Mathf.Max(5,numbers[i]):100;
                    Rect bar=new Rect(row.x,row.yMax-3,row.width,3);Widgets.DrawBoxSolid(bar,new Color(.13f,.18f,.22f));
                    Widgets.DrawBoxSolid(new Rect(bar.x,bar.y,bar.width*Mathf.Clamp01(numbers[i]/max),3),statColors[i]*new Color(.65f,.65f,.65f,1));
                    float a=Mathf.Clamp01(baselines[i]/max),b=Mathf.Clamp01(numbers[i]/max);Widgets.DrawBoxSolid(new Rect(bar.x+Mathf.Min(a,b)*bar.width,bar.y,Mathf.Abs(a-b)*bar.width,3),statColors[i]);
                    Widgets.DrawBoxSolid(new Rect(bar.x+a*bar.width,bar.y-1,1,5),TWLK_WorkbenchTheme.Ink);
                }
            }
            Widgets.EndScrollView();
            float y=r.yMax-35,buttonWidth=(r.width-34)/(model.Melee?2:3);
            if(TWLK_WorkbenchTheme.Button(new Rect(r.x+13,y,buttonWidth,28),TWLK_WorkbenchTheme.Tr("Installed"),compareInstalled))compareInstalled=true;
            if(TWLK_WorkbenchTheme.Button(new Rect(r.x+17+buttonWidth,y,buttonWidth,28),TWLK_WorkbenchTheme.Tr("Stock"),!compareInstalled))compareInstalled=false;
            if(model.Melee)return;
            string key=model.Mode==0?"TWLK_FireMode_Automatic":model.Mode==1?model.DraftStats.semiLabel??"TWLK_FireMode_SemiAutomatic":model.DraftStats.supLabel??"TWLK_FireMode_Suppressive";
            if(TWLK_WorkbenchTheme.Button(new Rect(r.x+21+buttonWidth*2,y,buttonWidth,28),TWLK_Translation.Get(key),false,model.DraftStats.hasSemiMode))model.Mode=(model.Mode+1)%(model.DraftStats.hasSupMode?3:2);
        }
        internal void Select(TWLK_AdjustableAttachment slot,bool rail=false)
        {
            if(!model.Melee&&TWLK_ExtensionRegistry.SlotDisabled(model.Profile,slot,ids[0])){hasSelection=false;return;}
            selected=slot;preview?.Select(slot);hasSelection=!model.Melee&&preview?.PartMovable==true;railTarget=rail&&CanMoveRail();
            if(hasSelection&&!origins.ContainsKey(slot))origins[slot]=model.Draft.Clone();
        }
        internal bool CanMoveRail()=>preview?.Rail!=null&&selected!=TWLK_AdjustableAttachment.Muzzle&&model.Draft.EffectiveRail(model.Profile,selected,ids[0],ids[4])!=TWLK_RailChoice.Native;
        internal void Move(int x,int y)
        {
            if(preview==null||!hasSelection||(!railTarget&&!preview.PartMovable))return;
            Rect b=preview.PartRect(model.Draft);if(railTarget){var a=preview.RailRect(model.Draft);b=Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin),Mathf.Min(a.yMin,b.yMin),Mathf.Max(a.xMax,b.xMax),Mathf.Max(a.yMax,b.yMax));}
            int oldX=railTarget?model.Draft.RailX(selected):model.Draft.X(selected),oldY=railTarget?model.Draft.RailY(selected):model.Draft.Y(selected);
            int minX=Mathf.CeilToInt(-b.xMin),maxX=Mathf.FloorToInt(preview.Width-b.xMax),minY=Mathf.CeilToInt(-b.yMin),maxY=Mathf.FloorToInt(preview.Height-b.yMax);
            if(minX<=maxX)x=oldX+Mathf.Clamp(x-oldX,minX,maxX);if(minY<=maxY)y=oldY+Mathf.Clamp(y-oldY,minY,maxY);
            if(x==oldX&&y==oldY)return;if(railTarget)model.Draft.MoveRailWithPart(selected,x,y);else model.Draft.Set(selected,x,y);
        }
        internal void Nudge(int x,int y){Move((railTarget?model.Draft.RailX(selected):model.Draft.X(selected))+x,(railTarget?model.Draft.RailY(selected):model.Draft.Y(selected))+y);CommitPosition();}
        void CommitPosition(){PositionCommits++;model.ApplyVisual();observedVisual=model.Draft.Key;}
        internal void RestorePosition()
        {
            if(!origins.TryGetValue(selected,out var before))return;
            bool geometryChanged=model.Draft.Rail(selected)!=before.Rail(selected);
            model.Draft.Set(selected,before.X(selected),before.Y(selected));model.Draft.SetRailOffset(selected,before.RailX(selected),before.RailY(selected));model.Draft.SetRail(selected,before.Rail(selected));
            if(geometryChanged)InvalidatePreview();railTarget=false;CommitPosition();
        }
        internal void SetRail(TWLK_RailChoice rail)
        {
            if(!TWLK_AttachmentRailRules.Allowed(model.Profile,selected,rail,ids[0],ids[4])||rail==model.Draft.EffectiveRail(model.Profile,selected,ids[0],ids[4]))return;
            model.Draft.SetRail(selected,rail);TWLK_AttachmentRailRules.AutoFit(model.Profile,selected,model.Draft,ids[0],ids[4]);railTarget=false;InvalidatePreview();CommitPosition();
        }
        void DrawPositionControls()
        {
            var box=SelectedRect().ExpandedBy(5);DrawStageSelectionCorners(box);
            Rect up=new Rect(box.center.x-12,box.y-29,24,24),down=new Rect(box.center.x-12,box.yMax+5,24,24),left=new Rect(box.x-29,box.center.y-12,24,24),right=new Rect(box.xMax+5,box.center.y-12,24,24);
            int step=Event.current.shift?5:1;
            if(Arrow(up,0))Nudge(0,-step);if(Arrow(down,1))Nudge(0,step);if(Arrow(left,2))Nudge(-step,0);if(Arrow(right,3))Nudge(step,0);
            float w=280,h=83;float y=box.y-h-38;if(y<stage.y+140)y=box.yMax+37;
            controls=new Rect(Mathf.Clamp(box.center.x-w/2,stage.x+8,stage.xMax-w-8),Mathf.Clamp(y,stage.y+8,stage.yMax-h-8),w,h);
            Widgets.DrawBoxSolid(controls,TWLK_WorkbenchTheme.Panel);TWLK_WorkbenchTheme.Border(controls,TWLK_WorkbenchTheme.Line);
            if(TWLK_WorkbenchTheme.Button(new Rect(controls.x+8,controls.y+7,60,30),TWLK_Translation.Get("TWLK_Adjust_TargetPart"),!railTarget))railTarget=false;
            if(TWLK_WorkbenchTheme.Button(new Rect(controls.x+74,controls.y+7,60,30),TWLK_Translation.Get("TWLK_Adjust_TargetRail"),railTarget,CanMoveRail()))railTarget=true;
            if(TWLK_WorkbenchTheme.Button(new Rect(controls.xMax-125,controls.y+7,117,30),TWLK_WorkbenchTheme.Tr("Restore")))RestorePosition();
            var choice=model.Draft.EffectiveRail(model.Profile,selected,ids[0],ids[4]);
            if(TWLK_WorkbenchTheme.Button(new Rect(controls.x+8,controls.y+43,w-16,31),TWLK_Translation.Get("TWLK_Adjust_Rail_"+choice),false,selected!=TWLK_AdjustableAttachment.Muzzle))
            {
                var options=new List<FloatMenuOption>();foreach(TWLK_RailChoice r in Enum.GetValues(typeof(TWLK_RailChoice)))if(TWLK_AttachmentRailRules.Allowed(model.Profile,selected,r,ids[0],ids[4])){var captured=r;options.Add(new FloatMenuOption(TWLK_Translation.Get("TWLK_Adjust_Rail_"+r),()=>SetRail(captured)));}Find.WindowStack.Add(new FloatMenu(options));
            }
        }
        bool Arrow(Rect r,int direction)
        {
            r.x=Mathf.Clamp(r.x,stage.x,stage.xMax-r.width);r.y=Mathf.Clamp(r.y,stage.y,stage.yMax-r.height);
            if(Event.current.type==EventType.Repaint){Widgets.DrawBoxSolid(r,TWLK_WorkbenchTheme.Panel);TWLK_WorkbenchTheme.Border(r,TWLK_WorkbenchTheme.Line);var c=r.center;var a=direction==0?new Vector2(-4,2):direction==1?new Vector2(-4,-2):direction==2?new Vector2(2,-4):new Vector2(-2,-4);var b=direction==0?new Vector2(0,-2):direction==1?new Vector2(0,2):direction==2?new Vector2(-2,0):new Vector2(2,0);var d=direction==0?new Vector2(4,2):direction==1?new Vector2(4,-2):direction==2?new Vector2(2,4):new Vector2(-2,4);Widgets.DrawLine(c+a,c+b,Color.white,1);Widgets.DrawLine(c+b,c+d,Color.white,1);}
            return GUI.enabled&&Widgets.ButtonInvisible(r,true);
        }
        void HandlePointer()
        {
            if(preview==null)return;var e=Event.current;
            if(pointerMode!=0&&GUIUtility.hotControl!=pointerControl)EndPointer(false);
            int control=GUIUtility.GetControlID(FocusType.Passive);
            if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape&&hasSelection){EndPointer(true);hasSelection=false;e.Use();return;}
            bool blocked=hasSelection&&controls.Contains(e.mousePosition);for(int i=0;i<CardCount;i++)blocked|=cards[i].Contains(e.mousePosition);
            if(!blocked&&stage.Contains(e.mousePosition))
            {
                if(e.type==EventType.ScrollWheel&&pointerMode==0){float next=Mathf.Clamp(zoom-e.delta.y*.1f,.6f,4);Vector2 anchor=e.mousePosition-stage.center;pan=anchor-(anchor-pan)*(next/zoom);zoom=next;e.Use();}
                if(e.type==EventType.MouseDown&&e.button==0&&GUIUtility.hotControl==0)
                {
                    var point=Dialog_TWLK_AttachmentAdjustment.CanvasPoint(image,e.mousePosition,preview.Width,preview.Height);
                    if(!model.Melee&&preview.TryHit(point,model.Draft,out var slot,out bool rail,new Vector2(5*preview.Width/image.width,5*preview.Height/image.height))){Select(slot,rail);pointerMode=hasSelection?2:1;}
                    else{hasSelection=false;pointerMode=1;}
                    pointerStart=e.mousePosition;panStart=pan;startX=railTarget?model.Draft.RailX(selected):model.Draft.X(selected);startY=railTarget?model.Draft.RailY(selected):model.Draft.Y(selected);gestureStart=model.Draft.Clone();pointerControl=control;GUIUtility.hotControl=control;e.Use();
                }
            }
            if(pointerMode!=0&&GUIUtility.hotControl==pointerControl&&e.type==EventType.MouseDrag)
            {
                if(pointerMode==1)pan=panStart+e.mousePosition-pointerStart;
                else{var delta=Dialog_TWLK_AttachmentAdjustment.DragDelta(image,pointerStart,e.mousePosition,preview.Width,preview.Height);Move(startX+(int)delta.x,startY+(int)delta.y);}e.Use();
            }
            if(pointerMode!=0&&e.rawType==EventType.MouseUp){EndPointer(false);if(e.type!=EventType.Used)e.Use();}
        }
        void EndPointer(bool cancel)
        {
            if(pointerMode==2){if(cancel&&gestureStart!=null)model.Draft.CopyFrom(gestureStart);else CommitPosition();}
            if(GUIUtility.hotControl==pointerControl)GUIUtility.hotControl=0;pointerMode=0;gestureStart=null;
        }
        public void Dispose(){EndPointer(false);surface.Dispose();preview?.Dispose();preview=null;foreach(var item in previewCache){item.Surface.Dispose();item.Preview.Dispose();}previewCache.Clear();cachedBytes=0;hex.Dispose();}
        readonly float[] cardLabelWidths=new float[8],cardLabelHeights=new float[8];
        readonly Rect[] thumbnailContent=new Rect[8];
        readonly string[] displayedIds=new string[8];
        readonly bool[] mountValid=new bool[8];
        bool cardStructure,cardSide;
        readonly string[] cardText=new string[8];
        Rect statsViewport;float statsContentHeight;
        static int CardSlot(int index)=>index==6?4:index==7?(int)TWLK_BattleRifleAttachmentSlot.Stock:index;
        Vector2 ConnectorStart(int index)
        {
            Rect card=cards[index];return new Vector2(Mathf.Clamp(mounts[index].x,card.x+16,card.xMax-16),card.center.y<stage.center.y?card.yMax:card.y);
        }
        void ChooseOption(string id)
        {
            int slot=CardSlot(pickerSlot);if(!ActiveSlot(pickerSlot)||model.Factory(slot))return;
            string current=displayedIds[pickerSlot];
            if(id==current && pickerSlot!=7)id=slot==0?TWLK_WeaponAttachmentProfiles.DefaultBarrel(model.Profile):slot==1?TWLK_WeaponAttachmentProfiles.DefaultFeed(model.Profile):null;
            if(id==current){pickerOpen=false;return;}
            if(!string.IsNullOrEmpty(id)&&id!=TWLK_WeaponAttachmentProfiles.DefaultBarrel(model.Profile)&&id!=TWLK_WeaponAttachmentProfiles.DefaultFeed(model.Profile)&&!TWLK_ResearchProgression.IsLoadoutPartAvailable(model.Profile,id))return;
            model.Choose(slot,pickerSlot==6,id);identity=null;detailId=null;detailScroll=Vector2.zero;pickerOpen=false;
        }
        void RefreshCard(int index)
        {
            int slot=CardSlot(index);
            string id=slot==4&&!model.Melee?TWLK_TacticalAttachments.ForRail(ids[4],ids[6],index==6):ids[index];
            displayedIds[index]=id;
            labels[index]=index==7?CardLabel(index,id):model.Factory(slot)?model.FactoryLabel(slot):string.IsNullOrEmpty(id)?"":PartLabel(id);
            cardLabelWidths[index]=-1f;
            thumbnails[index]=PartThumbnail(index,id,out thumbnailContent[index]);
        }
        readonly Dictionary<string,string> pickerNames=new Dictionary<string,string>();
        float pickerNameWidth=-1f;
        bool statsInitialized;

        // White-stage contrast only; retain the original four-corner geometry.
        static void DrawStageSelectionCorners(Rect r)
        {
            if(Event.current.type!=EventType.Repaint)return;
            float n=Mathf.Min(10f,Mathf.Min(r.width,r.height)*.35f);Color c=new Color(.16f,.22f,.28f);
            for(int i=0;i<4;i++)
            {
                bool right=(i&1)!=0,bottom=(i&2)!=0;float x=right?r.xMax-n:r.x,y=bottom?r.yMax-1:r.y;
                Widgets.DrawBoxSolid(new Rect(x,y,n,1.3f),c);Widgets.DrawBoxSolid(new Rect(right?r.xMax-1:r.x,bottom?r.yMax-n:r.y,1.3f,n),c);
            }
        }

    }
}
