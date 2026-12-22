using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // 改装界面用：从配件字符串 + 武器 def 推算有效数值，不依赖 live Comp 状态。
    public struct TWLK_WeaponStatSnapshot
    {
        public float range;
        public float armorPenetrationFactor;
        public float rpm;
        public float cooldownSeconds;
        public int magazine;
        public float reloadSeconds;
        // 配件带来的精度倍率（1 = 没变化）。运行时接口与自动化校验依赖这三个，
        // 所以保持原义不动。
        public float accNear;
        public float accMid;
        public float accFar;
        // 真正显示的精度：武器自身精度 × 该射速档的单发命中倍率 × 配件倍率，
        // 已经按游戏的方式夹到 100%。自动与单点各一套。
        public float accAutoNear, accAutoMid, accAutoFar;
        public float accSemiNear, accSemiMid, accSemiFar;
        public float accSupNear, accSupMid, accSupFar;
        // 该武器是否存在区别于全自动的第二档。机炮是 全自动／点射，其它枪是
        // 全自动／半自动，所以按钮文案由 semiLabel 决定，不能写死。
        public bool hasSemiMode;
        public string semiLabel;
        // Only expose suppression when this weapon actually supports that mode.
        public bool hasSupMode;
        public string supLabel;
    }

    public static class TWLK_ModStatsPreview
    {
        private const float AccNearCells = 6f;
        private const float AccMidCells = 20f;
        private const float AccFarCells = 35f;

        public static TWLK_WeaponStatSnapshot FromRifleLoadout(
            ThingDef weaponDef,
            CompProperties_TWLK_SingleShotFireModes props,
            TWLK_BattleRifleLoadout loadout,
            TWLK_SingleShotFireMode fireMode = TWLK_SingleShotFireMode.Automatic) =>
            FromRifleLoadout(weaponDef, props, loadout, fireMode, TWLK_WeaponEffect.Identity);

        public static TWLK_WeaponStatSnapshot FromRifleLoadout(ThingDef weaponDef, CompProperties_TWLK_SingleShotFireModes props,
            TWLK_BattleRifleLoadout loadout, TWLK_SingleShotFireMode fireMode, TWLK_WeaponEffect effects)
        {
            // Fixed-mode rifles are forced to SemiAutomatic by their live comp,
            // even when a preview caller uses this method's Automatic default.
            if (props != null && !props.allowFireModeSwitch)
                fireMode = TWLK_SingleShotFireMode.SemiAutomatic;

            float baseRange = BaseRange(weaponDef);
            float baseCd = BaseRangedCooldown(weaponDef);
            float modeFactor = props != null
                ? Mathf.Max(0.01f,
                    fireMode == TWLK_SingleShotFireMode.SemiAutomatic
                        ? props.semiAutomaticCooldownFactor
                        : fireMode == TWLK_SingleShotFireMode.Suppressive
                            ? Comp_TWLK_SingleShotFireModes.ResolvedSuppressiveCooldown(props)
                            : Comp_TWLK_SingleShotFireModes.ResolvedAutomaticBurstCooldown(props))
                : 1f;
            int defaultMag = props != null ? props.magazineCapacity : 20;
            float defaultReload = props != null ? props.reloadTimeSeconds : 2.2f;

            string barrel = loadout?.barrel;
            string feed = loadout?.feed;
            string sight = loadout?.sight;
            string grip = loadout?.grip;
            string special = loadout?.special;
            string muzzle = loadout?.muzzle;

            bool attachmentCadence = Comp_TWLK_SingleShotFireModes.AllowsAttachmentCadence(props);
            float effectCooldown = attachmentCadence ? effects.Cooldown : 1f;
            float cdFactor = attachmentCadence ? TWLK_WeaponAttachmentProfiles.CooldownFactor(
                TWLK_WeaponAttachmentProfiles.Normalize(props?.attachmentProfile),
                barrel, grip, muzzle, feed) : 1f;
            float cooldown = Mathf.Max(0.01f, baseCd * cdFactor * modeFactor * effectCooldown);
            // Nominal suppression cooldown rate; warmup, burst gaps and reload are excluded.
            // Display the configured continuous-fire rate in every accuracy view.
            // Fixed/two-mode guns retain their configured single-shot cadence as
            // the reference; no unsupported firing mode is added by this display.
            float displayModeFactor = props == null ? 1f :
                props.allowFireModeSwitch && props.allowSuppressiveFireMode
                    ? Comp_TWLK_SingleShotFireModes.ResolvedSuppressiveCooldown(props)
                    : Mathf.Max(0.01f, props.semiAutomaticCooldownFactor);
            float rpm = 60f / Mathf.Max(0.01f, baseCd * cdFactor * displayModeFactor * effectCooldown);

            return new TWLK_WeaponStatSnapshot
            {
                range = Mathf.Max(1f, baseRange +
                    TWLK_WeaponAttachmentProfiles.RangeOffset(barrel, special, muzzle) + effects.RangeOffset),
                armorPenetrationFactor =
                    TWLK_WeaponAttachmentProfiles.ArmorPenetrationFactor(barrel, muzzle) * effects.ArmorPenetration,
                cooldownSeconds = cooldown,
                rpm = rpm,
                magazine = props != null ? Comp_TWLK_SingleShotFireModes.CapacityForLoadout(props, feed, barrel)
                    : TWLK_WeaponAttachmentProfiles.MagazineCapacity(feed, defaultMag),
                reloadSeconds =
                    TWLK_WeaponAttachmentProfiles.ReloadTimeSeconds(feed, defaultReload),
                accNear = TWLK_WeaponAttachmentProfiles.AccuracyAtDistance(
                    barrel, sight, grip, special, AccNearCells, muzzle) * effects.Accuracy,
                accMid = TWLK_WeaponAttachmentProfiles.AccuracyAtDistance(
                    barrel, sight, grip, special, AccMidCells, muzzle) * effects.Accuracy,
                accFar = TWLK_WeaponAttachmentProfiles.AccuracyAtDistance(
                    barrel, sight, grip, special, AccFarCells, muzzle) * effects.Accuracy,
                accAutoNear = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccNearCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Automatic) * effects.Accuracy),
                accAutoMid = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccMidCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Automatic) * effects.Accuracy),
                accAutoFar = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccFarCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Automatic) * effects.Accuracy),
                accSemiNear = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccNearCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.SemiAutomatic) * effects.Accuracy),
                accSemiMid = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccMidCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.SemiAutomatic) * effects.Accuracy),
                accSemiFar = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccFarCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.SemiAutomatic) * effects.Accuracy),
                accSupNear = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccNearCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Suppressive, AccNearCells) * effects.Accuracy),
                accSupMid = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccMidCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Suppressive, AccMidCells) * effects.Accuracy),
                accSupFar = AbsoluteAccuracy(weaponDef, barrel, sight, grip, special, muzzle,
                    AccFarCells, ModeAccuracyFactor(props, TWLK_SingleShotFireMode.Suppressive, AccFarCells) * effects.Accuracy),
                hasSemiMode = props != null && props.allowFireModeSwitch,
                hasSupMode = props != null && props.allowFireModeSwitch && props.allowSuppressiveFireMode,
                supLabel = "TWLK_FireMode_Suppressive"
            };
        }

        // 该射速档的单发命中倍率。全自动连发是原版瞄准射击，不吃倍率；
        // 半自动按组件倍率（默认 ×1.5）；压制按采样距离解析曲线或组件固定覆写。
        private static float ModeAccuracyFactor(
            CompProperties_TWLK_SingleShotFireModes props, TWLK_SingleShotFireMode mode,
            float distance = 0f)
        {
            if (mode == TWLK_SingleShotFireMode.Automatic)
            {
                return 1f;
            }

            if (mode == TWLK_SingleShotFireMode.Suppressive)
            {
                return Comp_TWLK_SingleShotFireModes.ResolvedSuppressiveAccuracy(props, distance);
            }

            return props == null ? 1f : Comp_TWLK_SingleShotFireModes.ResolvedSemiAutomaticAccuracy(props);
        }

        // 全自动连发档的弹数：以武器 def 里全自动 verb 的 burstShotCount 为唯一
        // 来源，与组件 AutomaticBurstShotCount 同源；def 缺失时按 3 发兜底。
        public static int AutomaticBurstShotCount(ThingDef weaponDef) =>
            RifleBurstShotCount(weaponDef, TWLK_SingleShotFireMode.Automatic);

        public static int RifleBurstShotCount(
            ThingDef weaponDef, TWLK_SingleShotFireMode fireMode)
        {
            System.Type verbClass = fireMode == TWLK_SingleShotFireMode.SemiAutomatic
                ? typeof(Verb_TWLK_SemiAutomaticSingleShot)
                : fireMode == TWLK_SingleShotFireMode.Suppressive
                    ? typeof(Verb_TWLK_SuppressiveSingleShot)
                    : typeof(Verb_TWLK_AutomaticSingleShot);
            List<VerbProperties> verbs = weaponDef?.Verbs;
            if (verbs != null)
            {
                for (int i = 0; i < verbs.Count; i++)
                {
                    VerbProperties verb = verbs[i];
                    if (verb != null && verb.verbClass == verbClass)
                        return Mathf.Max(1, verb.burstShotCount);
                }
            }

            // Keep the established automatic fallback; other modes default to
            // one shot when their verb is missing from an incomplete preview.
            return fireMode == TWLK_SingleShotFireMode.Automatic ? 3 : 1;
        }

        // 真实精度 = 武器自身精度 × 该射速档倍率 × 配件倍率，再按游戏的方式夹到 100%。
        // 与 TWLK_ModularAmmo 的 Clamp01(factor * mult) 同一套算法。
        private static float AbsoluteAccuracy(ThingDef weaponDef,
            string barrel, string sight, string grip, string special, string muzzle,
            float cells, float modeFactor)
        {
            float weapon = WeaponAccuracyAt(weaponDef, cells);
            float attachments = TWLK_WeaponAttachmentProfiles.AccuracyAtDistance(
                barrel, sight, grip, special, cells, muzzle);
            return Mathf.Clamp01(weapon * modeFactor * attachments);
        }

        // 取武器 Def 自己的四档精度，按距离在各档之间线性过渡。分段沿用原版
        // 精度档的采样点（贴身 3、近距 12、中距 25、远距 40 格；两端保持端点值）。
        private static float WeaponAccuracyAt(ThingDef weaponDef, float cells)
        {
            if (weaponDef == null)
            {
                return 1f;
            }

            float touch = StatValue(weaponDef, StatDefOf.AccuracyTouch);
            float shortAcc = StatValue(weaponDef, StatDefOf.AccuracyShort);
            float medium = StatValue(weaponDef, StatDefOf.AccuracyMedium);
            float longAcc = StatValue(weaponDef, StatDefOf.AccuracyLong);
            if (cells <= 12f)
            {
                return Mathf.Lerp(touch, shortAcc, Mathf.Clamp01((cells - 3f) / 9f));
            }

            if (cells <= 25f)
            {
                return Mathf.Lerp(shortAcc, medium, Mathf.Clamp01((cells - 12f) / 13f));
            }

            if (cells <= 40f)
            {
                return Mathf.Lerp(medium, longAcc, Mathf.Clamp01((cells - 25f) / 15f));
            }

            return longAcc;
        }

        private static float StatValue(ThingDef weaponDef, StatDef stat)
        {
            if (weaponDef == null || stat == null)
            {
                return 1f;
            }

            float value = weaponDef.GetStatValueAbstract(stat);
            return value <= 0f ? 0f : Mathf.Min(1f, value);
        }

        public static TWLK_WeaponStatSnapshot FromAutocannonLoadout(
            ThingDef weaponDef,
            CompProperties_TWLK_Autocannon props,
            TWLK_AutocannonLoadout loadout,
            TWLK_AutocannonFireMode fireMode = TWLK_AutocannonFireMode.Auto) =>
            FromAutocannonLoadout(weaponDef, props, loadout, fireMode, TWLK_WeaponEffect.Identity);

        public static TWLK_WeaponStatSnapshot FromAutocannonLoadout(ThingDef weaponDef, CompProperties_TWLK_Autocannon props,
            TWLK_AutocannonLoadout loadout, TWLK_AutocannonFireMode fireMode, TWLK_WeaponEffect effects)
        {
            float baseRange = BaseRange(weaponDef);
            float baseCd = BaseRangedCooldown(weaponDef);
            int defaultMag = props != null ? props.magazineCapacity : 10;
            float defaultReload = props != null ? props.reloadTimeSeconds : 3f;

            string barrel = loadout?.barrel;
            string feed = loadout?.feed;
            string sight = loadout?.sight;
            string grip = loadout?.grip;
            string special = loadout?.special;
            string muzzle = loadout?.muzzle;

            float cdFactor = TWLK_AutocannonAttachmentUtility.CooldownFactor(barrel, muzzle, grip, feed);
            // 三档冷却一致：压制档精度已最低，不再额外加冷却惩罚（2026-09-26 统一）。
            float cooldown = Mathf.Max(0.01f, baseCd * cdFactor * effects.Cooldown);
            // The rate row always uses the suppressive one-shot cadence.
            float rpm = 60f / cooldown;

            return new TWLK_WeaponStatSnapshot
            {
                range = Mathf.Max(1f, baseRange +
                    TWLK_AutocannonAttachmentUtility.RangeOffset(barrel, special, muzzle) + effects.RangeOffset),
                armorPenetrationFactor =
                    TWLK_AutocannonAttachmentUtility.ArmorPenetrationFactor(barrel, muzzle) * effects.ArmorPenetration,
                cooldownSeconds = cooldown,
                rpm = rpm,
                magazine =
                    TWLK_AutocannonAttachmentUtility.MagazineCapacity(feed, defaultMag),
                reloadSeconds =
                    TWLK_AutocannonAttachmentUtility.ReloadTimeSeconds(feed, defaultReload),
                accNear = TWLK_AutocannonAttachmentUtility.AccuracyAtDistance(
                    barrel, sight, grip, special, AccNearCells, muzzle) * effects.Accuracy,
                accMid = TWLK_AutocannonAttachmentUtility.AccuracyAtDistance(
                    barrel, sight, grip, special, AccMidCells, muzzle) * effects.Accuracy,
                accFar = TWLK_AutocannonAttachmentUtility.AccuracyAtDistance(
                    barrel, sight, grip, special, AccFarCells, muzzle) * effects.Accuracy,
                // 机炮三档与模块化枪同规则（TWLK_Patch_ModularWeapon_FireModeAccuracy）：
                // 全自动连发 ×1.0、点射 ×1.5（PrecisionAccuracyFactor）、压制按距离曲线。
                // 霰弹的例外见该补丁，面板不区分弹药，按常规弹种显示。
                accAutoNear = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccNearCells, effects.Accuracy),
                accAutoMid = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccMidCells, effects.Accuracy),
                accAutoFar = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccFarCells, effects.Accuracy),
                accSemiNear = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccNearCells, Verb_TWLK_Autocannon.PrecisionAccuracyFactor * effects.Accuracy),
                accSemiMid = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccMidCells, Verb_TWLK_Autocannon.PrecisionAccuracyFactor * effects.Accuracy),
                accSemiFar = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccFarCells, Verb_TWLK_Autocannon.PrecisionAccuracyFactor * effects.Accuracy),
                accSupNear = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccNearCells, TWLK_Suppression.AccuracyFactorAtDistance(AccNearCells) * effects.Accuracy),
                accSupMid = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccMidCells, TWLK_Suppression.AccuracyFactorAtDistance(AccMidCells) * effects.Accuracy),
                accSupFar = AbsoluteAutocannonAccuracy(weaponDef, barrel, sight, grip, special, muzzle, AccFarCells, TWLK_Suppression.AccuracyFactorAtDistance(AccFarCells) * effects.Accuracy),
                // 机炮三档（Comp_TWLK_Autocannon.CycleFireMode）与模块化枪同规则，
                // 面板必须能切并给三套数值。
                hasSemiMode = true,
                semiLabel = "TWLK_FireMode_Precision",
                hasSupMode = true,
                supLabel = "TWLK_FireMode_Suppressive"
            };
        }

        // 机炮全自动连发档的弹数（与 Comp_TWLK_Autocannon.AutomaticBurstShotCount 同源）。
        public static int AutocannonBurstShotCount(ThingDef weaponDef)
        {
            List<VerbProperties> verbs = weaponDef?.Verbs;
            if (verbs != null)
            {
                for (int i = 0; i < verbs.Count; i++)
                {
                    VerbProperties verb = verbs[i];
                    if (verb != null &&
                        verb.verbClass == typeof(Verb_TWLK_Autocannon) &&
                        verb.warmupTime < 1f)
                    {
                        return Mathf.Max(1, verb.burstShotCount);
                    }
                }
            }

            return 3;
        }

        private static float AbsoluteAutocannonAccuracy(ThingDef weaponDef,
            string barrel, string sight, string grip, string special, string muzzle, float cells, float modeFactor)
        {
            float weapon = WeaponAccuracyAt(weaponDef, cells);
            float attachments = TWLK_AutocannonAttachmentUtility.AccuracyAtDistance(
                barrel, sight, grip, special, cells, muzzle);
            return Mathf.Clamp01(weapon * modeFactor * attachments);
        }

        public static TWLK_BattleRifleLoadout StockRifleLoadout(string profile)
        {
            return new TWLK_BattleRifleLoadout
            {
                barrel = TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile),
                feed = TWLK_WeaponAttachmentProfiles.DefaultFeed(profile),
                sight = null,
                grip = null,
                special = null
            };
        }

        public static TWLK_AutocannonLoadout StockAutocannonLoadout()
        {
            return new TWLK_AutocannonLoadout
            {
                barrel = Comp_TWLK_Autocannon.DefaultBarrelAttachment,
                feed = Comp_TWLK_Autocannon.TenRoundMagazineAttachment,
                sight = null,
                grip = null,
                special = null
            };
        }

        // Data views never change the weapon's actual firing mode.
        internal static int DefaultStatMode(TWLK_WeaponStatSnapshot snapshot, int currentMode = 0) =>
            snapshot.hasSemiMode && snapshot.hasSupMode ? 2 : NormalizeStatMode(snapshot, currentMode);

        internal static int NormalizeStatMode(TWLK_WeaponStatSnapshot snapshot, int mode)
        {
            if (!snapshot.hasSemiMode) return 1;
            int last = snapshot.hasSupMode ? 2 : 1;
            return mode >= 0 && mode <= last ? mode : 0;
        }

        public static void DrawPanel(
            Rect rect,
            TWLK_WeaponStatSnapshot stock,
            TWLK_WeaponStatSnapshot current)
        {
            Vector2 scrollPosition = Vector2.zero;
            int statMode = DefaultStatMode(current);
            bool compareInstalled = true;
            DrawPanel(rect, stock, current, ref scrollPosition, stock, ref statMode,
                ref compareInstalled);
        }

        public static void DrawPanel(
            Rect rect, TWLK_WeaponStatSnapshot stock, TWLK_WeaponStatSnapshot current,
            ref Vector2 scrollPosition)
        {
            int statMode = DefaultStatMode(current);
            bool compareInstalled = true;
            DrawPanel(rect, stock, current, ref scrollPosition, stock, ref statMode,
                ref compareInstalled);
        }

        public static void DrawPanel(
            Rect rect, TWLK_WeaponStatSnapshot stock, TWLK_WeaponStatSnapshot current,
            ref Vector2 scrollPosition, TWLK_WeaponStatSnapshot installed,
            ref int statMode)
        {
            bool compareInstalled = true;
            DrawPanel(rect, stock, current, ref scrollPosition, installed, ref statMode,
                ref compareInstalled);
        }

        public static void DrawPanel(
            Rect rect, TWLK_WeaponStatSnapshot stock, TWLK_WeaponStatSnapshot current,
            ref Vector2 scrollPosition, TWLK_WeaponStatSnapshot installed,
            ref int statMode, ref bool compareInstalled)
        {
            statMode = NormalizeStatMode(current, statMode);
            // 对比目标是面板状态，但必须由窗口字段跨帧保存；局部变量每帧都会
            // 重置，点「对比出厂」只会生效一帧，看起来就是点不动。
            TWLK_WeaponModificationUi.DrawPanel(rect);
            Rect inner = rect.ContractedBy(10f);
            float headerHeight = 36f;
            TWLK_WeaponModificationUi.DrawHeader(
                new Rect(inner.x, inner.y, inner.width, headerHeight),
                TWLK_Translation.Get("TWLK_Stats_Title"), null);
            // 精度数据视图摆在标题右侧，固定模式不放切换按钮。
            // 面板档位 0=全自动 1=半自动/点射 2=压制；不支持压制的枪不循环到 2。
            if (current.hasSemiMode)
            {
                float modeWidth = Mathf.Min(104f, inner.width * 0.42f);
                string modeKey = statMode == 0
                    ? "TWLK_FireMode_Automatic"
                    : statMode == 1
                        ? current.semiLabel ?? "TWLK_FireMode_SemiAutomatic"
                        : current.supLabel ?? "TWLK_FireMode_Suppressive";
                if (TWLK_WeaponModificationUi.Button(
                    new Rect(inner.xMax - modeWidth, inner.y + 4f, modeWidth,
                        headerHeight - 9f),
                    TWLK_Translation.Get(modeKey), true))
                    statMode = (statMode + 1) % (current.hasSupMode ? 3 : 2);
            }
            float half = (inner.width - 4f) * 0.5f;
            if (TWLK_WeaponModificationUi.Button(
                new Rect(inner.x, inner.y + 44f, half, 28f),
                TWLK_Translation.Get("TWLK_UI_CompareInstalled"), compareInstalled))
                compareInstalled = true;
            if (TWLK_WeaponModificationUi.Button(
                new Rect(inner.x + half + 4f, inner.y + 44f, half, 28f),
                TWLK_Translation.Get("TWLK_UI_CompareStock"), !compareInstalled))
                compareInstalled = false;
            if (compareInstalled) stock = installed;
            float listTop = inner.y + 84f;
            float listHeight = Mathf.Max(1f, inner.yMax - listTop);
            float contentHeight = 8f * TWLK_WeaponModificationUi.StatRowStride;
            bool needsScroll = contentHeight > listHeight;
            float listWidth = Mathf.Max(1f, inner.width -
                (needsScroll ? TWLK_WeaponModificationUi.ScrollbarWidth : 0f));
            Rect listRect = new Rect(inner.x, listTop, inner.width, listHeight);
            float drawX = 0f;
            float y = 0f;
            Widgets.BeginScrollView(listRect, ref scrollPosition,
                new Rect(0f, 0f, listWidth, Mathf.Max(listHeight, contentHeight)));

            // 全部对比增量统一显示为百分比：原始量用相对变化，已是百分比的属性用百分点差。
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_Range"),
                 stock.range, current.range, absolute: false, rowIndex: 0);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_ArmorPenetration"),

                stock.armorPenetrationFactor, current.armorPenetrationFactor, absolute: false, percentPoints: true, rowIndex: 1);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_RateOfFire"),
                 stock.rpm, current.rpm, absolute: false, rowIndex: 2);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_Magazine"),
                 stock.magazine, current.magazine, absolute: false, rowIndex: 3);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_Reload"),

                stock.reloadSeconds, current.reloadSeconds, absolute: false, invertDelta: true, rowIndex: 4);
            // 精度显示真实值：武器自身精度 × 该射速档倍率 × 配件倍率，已夹到 100%。
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_NearAccuracy"),
                 ModeAcc(stock, statMode, stock.accAutoNear, stock.accSemiNear, stock.accSupNear),
                 ModeAcc(current, statMode, current.accAutoNear, current.accSemiNear, current.accSupNear),
                 absolute: false, percentPoints: true, rowIndex: 5);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_MidAccuracy"),
                 ModeAcc(stock, statMode, stock.accAutoMid, stock.accSemiMid, stock.accSupMid),
                 ModeAcc(current, statMode, current.accAutoMid, current.accSemiMid, current.accSupMid),
                 absolute: false, percentPoints: true, rowIndex: 6);
            DrawStatRow(drawX, ref y, listWidth, TWLK_Translation.Get("TWLK_Stats_FarAccuracy"),
                 ModeAcc(stock, statMode, stock.accAutoFar, stock.accSemiFar, stock.accSupFar),
                 ModeAcc(current, statMode, current.accAutoFar, current.accSemiFar, current.accSupFar),
                 absolute: false, percentPoints: true, rowIndex: 7);

            Widgets.EndScrollView();
        }

        private static float ModeAcc(
            TWLK_WeaponStatSnapshot snapshot, int statMode,
            float auto, float semi, float suppressive)
        {
            statMode = NormalizeStatMode(snapshot, statMode);
            if (statMode == 0)
            {
                return auto;
            }

            return statMode == 1 ? semi : suppressive;
        }

        private sealed class RowText
        {
            internal float Stock, Current;
            internal bool Wide;
            internal object Language;
            internal string Value, Delta, Comparison, Tip;
            internal Color Color;
        }
        private static readonly RowText[] RowTexts = new RowText[8];

        private static void DrawStatRow(
            float x,
            ref float y,
            float width,
            string label,
            float stock,
            float current,
            bool absolute,
            bool invertDelta = false,
            bool percentPoints = false,
            int rowIndex = 0)
        {
            float top = y;
            y += TWLK_WeaponModificationUi.StatRowStride;
            if (Event.current.type != EventType.Repaint) return;
            Rect row = new Rect(x, top, width, TWLK_WeaponModificationUi.StatRowHeight);
            TWLK_WeaponModificationUi.DrawStatsRowBackground(row, rowIndex);
            bool wide = width >= 270f;
            RowText text = RowTexts[rowIndex];
            if (text == null || text.Stock != stock || text.Current != current || text.Wide != wide
                || !ReferenceEquals(text.Language, LanguageDatabase.activeLanguage))
            {
                string value = FormatValue(current, rowIndex);
                string baseline = FormatValue(stock, rowIndex);
                string delta = FormatDelta(stock, current, absolute, invertDelta, percentPoints);
                bool improved = invertDelta ? current < stock : current > stock;
                text = new RowText { Stock = stock, Current = current, Wide = wide,
                    Language = LanguageDatabase.activeLanguage, Value = value,
                    Color = delta == null ? TWLK_WeaponModificationUi.TextDimColor : DeltaColor(stock, current, invertDelta),
                    Delta = delta == null ? "=" : (improved ? "▲ " : "▼ ") + delta,
                    Comparison = wide ? baseline + " → " + value : TWLK_Translation.Format("TWLK_UI_BeforeValue", baseline),
                    Tip = label + "\n" + TWLK_Translation.Format("TWLK_UI_StatComparison", baseline, value, delta ?? "=") };
                RowTexts[rowIndex] = text;
            }
            string valueText = text.Value;
            Color color = text.Color;
            float valueWidth = Mathf.Min(82f, row.width * 0.36f);
            TWLK_WeaponModificationUi.Label(
                new Rect(row.x + 8f, row.y, row.width - valueWidth - 20f, 24f),
                label, TWLK_WeaponModificationUi.TextDimColor);
            TWLK_WeaponModificationUi.Label(
                new Rect(row.xMax - valueWidth - 8f, row.y, valueWidth, 24f),
                valueText, Color.white, GameFont.Small, TextAnchor.MiddleRight);

            const float deltaWidth = 90f;
            Rect deltaBox = new Rect(row.xMax - deltaWidth - 7f, row.y + 24f, deltaWidth, 24f);
            Widgets.DrawBoxSolid(deltaBox, new Color(color.r, color.g, color.b, 0.12f));
            GUI.color = new Color(color.r, color.g, color.b, 0.7f);
            Widgets.DrawBox(deltaBox, 1);
            GUI.color = Color.white;
            string deltaText = text.Delta;
            TWLK_WeaponModificationUi.Label(deltaBox, deltaText, color,
                GameFont.Small, TextAnchor.MiddleCenter);
            string comparison = text.Comparison;
            TWLK_WeaponModificationUi.Label(
                new Rect(row.x + 8f, row.y + 24f, row.width - deltaWidth - 25f, 24f),
                comparison, TWLK_WeaponModificationUi.TextDimColor);
            if (Mouse.IsOver(row))
                TooltipHandler.TipRegion(row, text.Tip);
        }

        private static string FormatValue(float value, int rowIndex) => rowIndex == 0 ? FormatCells(value)
            : rowIndex == 2 ? FormatRpm(value) : rowIndex == 3 ? value.ToString("0")
            : rowIndex == 4 ? FormatSeconds(value) : FormatPercent(value);

        private static string FormatDelta(
            float stock, float current, bool absolute, bool invertDelta, bool percentPoints = false)
        {
            if (Mathf.Approximately(stock, current))
            {
                return null;
            }

            if (absolute)
            {
                float d = current - stock;
                string sign = d > 0f ? "+" : string.Empty;
                if (Mathf.Abs(d - Mathf.Round(d)) < 0.05f)
                {
                    return sign + Mathf.RoundToInt(d);
                }

                return sign + d.ToString("0.#");
            }

            if (percentPoints)
            {
                // 10%→20% 显示 +10%，不是相对旧值的 +100%。
                float d = (current - stock) * 100f;
                string sign = d > 0f ? "+" : string.Empty;
                return sign + Mathf.RoundToInt(d) + "%";
            }

            if (Mathf.Approximately(stock, 0f))
            {
                return null;
            }

            // 换弹时间：invertDelta 只影响颜色（更短=绿），百分比仍按数值变化。
            float pct = (current / stock - 1f) * 100f;
            string pctSign = pct > 0f ? "+" : string.Empty;
            return pctSign + pct.ToString("0") + "%";
        }

        private static Color DeltaColor(float stock, float current, bool invertDelta)
        {
            bool improved = invertDelta ? current < stock : current > stock;
            if (Mathf.Approximately(stock, current))
            {
                return Color.white;
            }

            return improved
                ? TWLK_WeaponModificationUi.PositiveColor
                : new Color(0.95f, 0.45f, 0.4f);
        }

        private static string FormatCells(float v)
        {
            return Mathf.Approximately(v, Mathf.Round(v))
                ? Mathf.RoundToInt(v).ToString()
                : v.ToString("0.#");
        }

        private static string FormatPercent(float factor)
        {
            return Mathf.RoundToInt(factor * 100f) + "%";
        }

        private static string FormatRpm(float rpm)
        {
            return Mathf.RoundToInt(rpm).ToString();
        }

        private static string FormatSeconds(float seconds)
        {
            return TWLK_Translation.Format("TWLK_Stats_Seconds", seconds.ToString("0.#"));
        }

        private static float BaseRange(ThingDef weaponDef)
        {
            List<VerbProperties> verbs = weaponDef?.Verbs;
            if (verbs == null || verbs.Count == 0)
            {
                return 1f;
            }

            float best = 0f;
            for (int i = 0; i < verbs.Count; i++)
            {
                if (verbs[i] != null && verbs[i].range > best)
                {
                    best = verbs[i].range;
                }
            }

            return Mathf.Max(1f, best);
        }

        private static float BaseRangedCooldown(ThingDef weaponDef)
        {
            if (weaponDef == null)
            {
                return 1f;
            }

            return Mathf.Max(0.01f, weaponDef.GetStatValueAbstract(StatDefOf.RangedWeapon_Cooldown));
        }
    }
}
