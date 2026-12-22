using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;
namespace TWLK.SkinsPreview15
{
    // Bind the game's complete canvas only to the 15 Dec artwork list.
    // The workbench itself selects the separate structure and dragging views.
    [StaticConstructorOnStartup]
    internal static class Preview
    {
        static readonly HashSet<string> profiles = new HashSet<string>(StringComparer.Ordinal);
        static FieldInfo model, profile, complete;
        static MethodInfo renderer;
        static Preview()
        {
            const string owner = "laors.tianwailaike.skins15.preview";
            var h = new Harmony(owner);
            try
            {
                using (var reader = new StreamReader(typeof(Preview).Assembly.GetManifestResourceStream("items.tsv")))
                {
                    string line;
                    while ((line=reader.ReadLine())!=null)
                        if (!string.IsNullOrWhiteSpace(line)) profiles.Add(line.Split('\t')[0]);
                }
                var dialog = typeof(Dialog_TWLK_BattleRifleModification);
                var create = AccessTools.DeclaredMethod(dialog,"CreateWorkbench",Type.EmptyTypes);
                model = AccessTools.Field(create.ReturnType,"model");
                profile = AccessTools.Field(model.FieldType,"Profile");
                complete = AccessTools.Field(model.FieldType,"CompletePreview");
                renderer = AccessTools.DeclaredMethod(dialog,"CompletePreviewForWorkbench",new[]{typeof(int)});
                if (profile?.FieldType!=typeof(string) || complete?.FieldType!=typeof(Func<int,Texture2D>)
                    || renderer?.ReturnType!=typeof(Texture2D) || renderer.IsStatic)
                    throw new MissingMemberException("Workbench preview API");
                h.Patch(create,postfix:new HarmonyMethod(typeof(Preview),nameof(Attach)));
                Log.Message("[TWLK.SkinsPreview15] Complete preview available for "+profiles.Count+" profiles");
            }
            catch (Exception e)
            {
                h.UnpatchAll(owner);
                Log.Error("[TWLK.SkinsPreview15] "+e);
            }
        }
        static void Attach(Dialog_TWLK_BattleRifleModification __instance, object __result)
        {
            if (__result==null) return;
            var m = model.GetValue(__result);
            if (m==null || complete.GetValue(m)!=null || !profiles.Contains(profile.GetValue(m) as string)) return;
            complete.SetValue(m, renderer.CreateDelegate(typeof(Func<int,Texture2D>), __instance));
        }
    }
}
