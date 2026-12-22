using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;
using Profiles = TWLK.TWLK_WeaponAttachmentProfiles;

namespace TWLK.Skins15
{
    internal static class MenuIcons
    {
        // These textures belong to definitions, not the evictable instance cache.
        static readonly HashSet<Texture> originals = new HashSet<Texture>();
        static void Recognize(Texture texture, ref bool __result)
        {
            if (!__result && texture != null && originals.Contains(texture)) __result = true;
        }

        internal static void Install(Harmony harmony)
        {
            var method = AccessTools.DeclaredMethod(Picker.Host("WeaponUiIcons"), "IsDynamicIcon", new [] { typeof(Texture) });
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(MenuIcons), nameof(Recognize)));
            LongEventHandler.ExecuteWhenFinished(Initialize);
        }

        static void Initialize()
        {
            var render = AccessTools.DeclaredMethod(typeof(TWLK_BattleRifleAttachmentGraphics), "CreateAdjustedTexture");
            using (var reader = new StreamReader(typeof(MenuIcons).Assembly.GetManifestResourceStream("skins-items.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var pair = line.Split('\t');
                    string profile = pair[0];
                    try
                    {
                        var def = DefDatabase<ThingDef>.GetNamed(pair[1]);
                        var variant = Profiles.DefaultBarrel(profile);
                        if (Paint.Find(profile,variant)==null) throw new InvalidDataException("Missing stock artwork");
                        var value = (Texture2D)render.Invoke(null, new object[] {
                            profile,variant,Profiles.DefaultFeed(profile),null,null,null,null,
                            false,true,new TWLK_AttachmentVisualAdjustment(),null,null,false
                        });
                        if (value == null || value == BaseContent.BadTex || value.width != 256 || value.height != 256)
                            throw new InvalidDataException("Invalid stock icon");
                        originals.Add(value);
                        def.uiIcon = value;
                        // The new square icon includes its own transparent margin.
                        if (def.defName == "TWLK_Gun_BattleRifle" && Mathf.Approximately(def.uiIconScale, 1.35f))
                            def.uiIconScale = 1f;
                    }
                    catch (Exception error) { Log.Error("[TWLK.Skins15] Menu icon " + profile + " " + error); }
                }
            }
            Log.Message("[TWLK.Skins15] Independent menu icons " + originals.Count);
        }
    }
}
