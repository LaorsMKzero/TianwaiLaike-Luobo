using System;
using System.Collections.Generic;
using Verse;

namespace TWLK
{
    public static class TWLK_Translation
    {
        // UI draws the same few hundred keys every frame; language instances are
        // stable, so cache the resolved string instead of reflecting each call.
        private readonly struct CacheKey : IEquatable<CacheKey>
        {
            private readonly LoadedLanguage language;
            private readonly string key;
            public CacheKey(LoadedLanguage language, string key)
            { this.language = language; this.key = key; }
            public bool Equals(CacheKey other) =>
                ReferenceEquals(language, other.language) && key == other.key;
            public override bool Equals(object obj) => obj is CacheKey other && Equals(other);
            public override int GetHashCode() => (language.GetHashCode() * 397) ^ key.GetHashCode();
        }

        private static readonly Dictionary<CacheKey, string> TextCache =
            new Dictionary<CacheKey, string>();

        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            // These are public fields in the supported RimWorld 1.6 assembly.
            if (TryGetText(LanguageDatabase.activeLanguage, key, out string text) ||
                TryGetText(LanguageDatabase.defaultLanguage, key, out text))
            {
                return text;
            }

            return key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Get(key), args);
        }

        public static string DefLabel(string defName, string fallback)
        {
            if (!string.IsNullOrEmpty(defName))
            {
                // Ammo menus and Def info must use the same injected text.
                // Old Keyed copies remain compatible, but cannot override it.
                TWLK_AmmoDef ammo = DefDatabase<TWLK_AmmoDef>.GetNamedSilentFail(defName);
                if (ammo != null)
                {
                    return ammo.LabelCap;
                }

                TWLK_AmmoCaliberDef caliber =
                    DefDatabase<TWLK_AmmoCaliberDef>.GetNamedSilentFail(defName);
                if (caliber != null)
                {
                    return caliber.LabelCap;
                }

                string key = "TWLK_DefLabel_" + defName;
                string translated = Get(key);
                if (translated != key)
                {
                    return translated;
                }
            }

            return fallback;
        }

        public static string DefDescription(string defName, string fallback)
        {
            if (!string.IsNullOrEmpty(defName))
            {
                TWLK_AmmoDef ammo = DefDatabase<TWLK_AmmoDef>.GetNamedSilentFail(defName);
                if (ammo != null)
                {
                    return ammo.description;
                }

                string key = "TWLK_DefDescription_" + defName;
                string translated = Get(key);
                if (translated != key)
                {
                    return translated;
                }
            }

            return fallback;
        }

        private static bool TryGetText(LoadedLanguage language, string key, out string text)
        {
            text = null;
            if (language == null)
            {
                return false;
            }

            CacheKey cacheKey = new CacheKey(language, key);
            if (TextCache.TryGetValue(cacheKey, out text))
            {
                return true;
            }

            if (!language.TryGetTextFromKey(key, out TaggedString translated))
            {
                return false;
            }

            text = translated.ToString();
            if (TextCache.Count >= 8192)
            {
                TextCache.Clear();
            }

            TextCache[cacheKey] = text;
            return true;
        }
    }
}
