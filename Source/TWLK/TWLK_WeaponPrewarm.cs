using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // 地图载入阶段预热武器贴图合成，消除首见换枪顿卡；运行期只为未在载入
    // 阶段出现的新地图/武器保留低频兜底。每次合成同时供世界贴图和图标使用。
    // 2026-09-24：预热原先只走图标路径（TWLK_WeaponUiIcons.For），世界内首次
    // 绘制仍要再做一次全画布合成 + GPU 上传——这就是"只有本 Mod 武器会顿卡"
    // 的主因（原版武器永远不合成）。现在同一份合成像素同时喂世界贴图与图标。
    // 收集范围也从殖民者扩到所有在场小人（含敌人）与地面武器。
    [StaticConstructorOnStartup]
    internal static class TWLK_WeaponPrewarm
    {
        private static bool _active;
        private static bool _completed;
        private static readonly List<ThingWithComps> _queue = new List<ThingWithComps>();
        private static readonly HashSet<int> _seen = new HashSet<int>();
        private static readonly HashSet<int> _warmedThingIds = new HashSet<int>();
        // 第二阶段：所有支持配件的武器 def 的出厂配置（含尚未出现在地图上的枪）。
        private static readonly List<string> _defProfiles = new List<string>();
        private static readonly List<bool> _defIsCannon = new List<bool>();
        private static int _defIndex;
        private static int _index;
        private static int _equipmentCount;
        private static int _startTick = -1;
        private static Map _map;
        // 平滑预热尖峰：一次合成实测可达 ~150ms，若逐帧连做，进图后约 5-7 秒内
        // 任何操作（征召、移动）都会撞上一串大尖峰。按上一件的实际耗时歇若干帧，
        // 把单帧影响摊平到 ~8ms 量级。
        private const float TargetFrameCostMs = 8f;
        private const int MaxRestFrames = 45;
        private static int _restFrames;
        // A save can restore Pawn equipment after Map.FinalizeInit. Rescan while
        // the map settles, then keep a cheap periodic scan for spawned/recruited
        // pawns that did not pass through the equipment-added hook.
        private const int InitialScanInterval = 30;
        private const int SettlingScanTicks = 900;
        private const int SteadyScanInterval = 600;
        private static int _nextSupplementalScanTick = -1;
        private static int _settlingScanUntilTick = -1;
        private static Map _queuedFinalizeMap;
        private static int _syncWarmLogCount;

        private static bool hasFrameDriver;
        private static bool hasGameFinalize;

        static TWLK_WeaponPrewarm()
        {
            var harmony = new Harmony("twlk.prewarm");
            // Independent registrations: a missing per-frame entry must not
            // suppress either loading callback or the direct lazy cache path.
            hasFrameDriver = Install(harmony, typeof(Game), "UpdatePlay", nameof(Tick));
            if (!hasFrameDriver)
                hasFrameDriver = Install(harmony, typeof(Root_Play), "Update", nameof(Tick));
            bool mapFinalize = Install(harmony, typeof(Map), "FinalizeInit", nameof(OnMapFinalizeInit));
            hasGameFinalize = Install(harmony, typeof(Game), "FinalizeInit", nameof(OnGameFinalizeInit));
            if (!hasFrameDriver)
                TWLK_PatchSafety.Degraded("weapon-prewarm-frame", "no supported frame driver; loading callbacks and existing dynamic-graphic lazy caches remain");
            if (!hasGameFinalize && !mapFinalize)
                TWLK_PatchSafety.Degraded("weapon-prewarm-load", "no supported loading callback; existing on-demand graphics remain, first-use hitch possible");
            TWLK_PatchSafety.Run("prewarm-audit-capture", () => TWLK_PatchSafety.CaptureOwned(harmony));
        }

        private static bool Install(Harmony harmony, Type type, string name, string hook)
        {
            MethodInfo target = TWLK_PatchSafety.ExactMethod(type, name, typeof(void), Type.EmptyTypes);
            if (target == null) return false;
            bool installed = false;
            TWLK_PatchSafety.Run("prewarm-register:" + type.Name + "." + name, () =>
            {
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(TWLK_WeaponPrewarm), hook));
                installed = Harmony.GetPatchInfo(target)?.Postfixes.Any(patch => patch.owner == harmony.Id && patch.PatchMethod.Name == hook) == true;
            });
            return installed;
        }

        // Map.FinalizeInit runs as part of RimWorld's loading long event.  Keep
        // collection in the load tail, then warm the final equipment set once
        // Game.FinalizeInit has restored every saved pawn.
        private static void OnMapFinalizeInit(Map __instance)
        {
            if (__instance == null || _queuedFinalizeMap == __instance)
            {
                return;
            }

            // Save loading runs Map.FinalizeInit on LongEventHandler's worker
            // thread. Unity textures and GraphicDatabase must be touched on the
            // main thread, so finish the expensive work in the long-event tail.
            _queuedFinalizeMap = __instance;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (_queuedFinalizeMap == __instance)
                {
                    _queuedFinalizeMap = null;
                }

                if (__instance == null || !UnityData.IsInMainThread)
                {
                    return;
                }

                Reset(__instance);
                if (!hasFrameDriver && !hasGameFinalize)
                {
                    Collect(__instance);
                    WarmSynchronously();
                }
            });
        }

        private static void OnGameFinalizeInit(Game __instance)
        {
            if (__instance == null)
            {
                return;
            }

            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (!UnityData.IsInMainThread)
                {
                    return;
                }

                Map map = __instance.CurrentMap;
                if (map == null)
                {
                    return;
                }

                // Build one final queue after all saved pawn equipment is
                // restored.  Complete it while the load screen still owns the
                // frame so the first movement command cannot trigger a texture
                // or material build.
                Reset(map);
                Collect(map);

                WarmSynchronously();
            });
        }

        private static void WarmSynchronously()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            int queuedCount = _queue.Count;
            int equipmentCount = _equipmentCount;
            int profileCount = _defProfiles.Count;
            bool eager = TWLK_WeaponUiIcons.EagerWorldIcons;
            TWLK_WeaponUiIcons.EagerWorldIcons = true;
            try
            {
                for (int i = 0; i < _queue.Count; i++)
                {
                    WarmWeapon(_queue[i]);
                }

                for (int i = 0; i < _defProfiles.Count; i++)
                {
                    try
                    {
                        if (_defIsCannon[i])
                        {
                            _ = TWLK_AutocannonAttachmentGraphics.StockTextureFor();
                        }
                        else
                        {
                            _ = TWLK_BattleRifleAttachmentGraphics.StockTextureFor(_defProfiles[i]);
                        }
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[TWLK] 载入阶段预热出厂配置失败 " + _defProfiles[i] + ": " + e.Message);
                    }
                }

                Complete();
            }
            finally
            {
                TWLK_WeaponUiIcons.EagerWorldIcons = eager;
                if (_syncWarmLogCount++ < 4)
                {
                    Log.Message("[TWLK] load weapon prewarm queued=" + queuedCount
                        + " equipped=" + equipmentCount + " profiles=" + profileCount
                        + " elapsedMs=" + stopwatch.Elapsed.TotalMilliseconds.ToString("F1"));
                }
            }
        }

        private static void WarmWeapon(ThingWithComps weapon)
        {
            if (weapon == null || weapon.Destroyed || !TWLK_WeaponUiIcons.Supports(weapon.def))
            {
                return;
            }

            try
            {
                var graphics = TWLK_ModularWeaponUtility
                    .InterfaceFor<ITWLK_DynamicWeaponGraphic>(weapon);
                if (graphics != null)
                {
                    // Ground and equipment rendering use separate Graphic cache keys.
                    // Warm only the state this instance currently uses; warming both
                    // states doubled load-time material work for every equipped gun.
                    bool drawingEquipment = weapon.ParentHolder is Pawn_EquipmentTracker;
                    bool previousDrawingEquipment = TWLK_ModularWeaponGraphicContext.DrawingEquipment;
                    try
                    {
                        TWLK_ModularWeaponGraphicContext.DrawingEquipment = drawingEquipment;
                        Graphic graphic = graphics.DynamicGraphic;
                        if (graphic != null)
                        {
                            _ = graphic.MatSingle;
                            _ = graphic.MatSingleFor(weapon);
                        }
                    }
                    finally
                    {
                        TWLK_ModularWeaponGraphicContext.DrawingEquipment = previousDrawingEquipment;
                    }
                }

                _ = TWLK_WeaponUiIcons.For(weapon);
                _warmedThingIds.Add(weapon.thingIDNumber);
            }
            catch (Exception e)
            {
                Log.Warning("[TWLK] 载入阶段预热武器失败 " + weapon.def.defName + ": " + e.Message);
            }
        }

        private static void Tick()
        {
            // FinalizeInit can run before the program state changes to Playing.
            // Keep a completed load-time warmup intact across that transition;
            // otherwise the fallback path starts another 300-tick warmup window
            // immediately after the player can begin moving pawns.
            if (Current.ProgramState != ProgramState.Playing)
            {
                if (!_completed)
                {
                    Reset(null);
                }
                return;
            }

            Map map = Find.CurrentMap;
            if (map == null)
            {
                if (!_completed)
                {
                    Reset(null);
                }
                return;
            }
            if (_map != map)
            {
                Reset(map);
            }
            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            if (_completed)
            {
                if (ticksGame >= _nextSupplementalScanTick)
                {
                    bool foundNewWeapon = CollectNewMapWeapons(map);
                    int interval = ticksGame <= _settlingScanUntilTick
                        ? InitialScanInterval
                        : SteadyScanInterval;
                    _nextSupplementalScanTick = ticksGame + interval;
                    if (foundNewWeapon)
                    {
                        _completed = false;
                        _active = true;
                        _index = 0;
                        _restFrames = 0;
                    }
                }

                if (_completed)
                {
                    return;
                }
            }

            if (_restFrames > 0)
            {
                _restFrames--;
                return;
            }

            if (!_active)
            {
                if (_startTick < 0) _startTick = ticksGame;
                if (ticksGame - _startTick < 300) return;
                Collect(map);
                // 实例队列为空也要走 def 级出厂预热——地图上还没有本 Mod 武器
                // （空档/原版开局）时恰恰是 def 预热唯一的机会。
                if (_queue.Count == 0 && _defIndex >= _defProfiles.Count)
                {
                    _completed = true;
                    return;
                }
                _active = true; _index = 0;
            }
            if (_index >= _queue.Count)
            {
                // 第二阶段：def 级出厂配置，每帧一把。覆盖制作/交易/空投拿到的新枪。
                if (_defIndex < _defProfiles.Count)
                {
                    int i = _defIndex++;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        if (_defIsCannon[i]) _ = TWLK_AutocannonAttachmentGraphics.StockTextureFor();
                        else _ = TWLK_BattleRifleAttachmentGraphics.StockTextureFor(_defProfiles[i]);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[TWLK] 预热出厂配置失败 " + _defProfiles[i] + ": " + e.Message);
                    }
                    finally
                    {
                        RestAfterWork(sw.Elapsed.TotalMilliseconds);
                    }
                    return;
                }
                Complete();
                return;
            }
            var weapon = _queue[_index++];
            if (weapon != null && !weapon.Destroyed && TWLK_WeaponUiIcons.Supports(weapon.def))
            {
                bool eager = TWLK_WeaponUiIcons.EagerWorldIcons;
                TWLK_WeaponUiIcons.EagerWorldIcons = true;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    WarmWeapon(weapon);
                }
                finally
                {
                    TWLK_WeaponUiIcons.EagerWorldIcons = eager;
                    RestAfterWork(sw.Elapsed.TotalMilliseconds);
                }
            }
        }

        private static void RestAfterWork(double workMs)
        {
            if (workMs <= TargetFrameCostMs)
            {
                return;
            }

            int rest = (int)(workMs / TargetFrameCostMs);
            _restFrames = rest > MaxRestFrames ? MaxRestFrames : rest;
        }

        private static void Collect(Map map)
        {
            _queue.Clear();
            _seen.Clear();
            _equipmentCount = 0;
            if (map == null) return;
            foreach (var pawn in map.mapPawns.AllPawnsSpawned)
            {
                AddWeapon(pawn?.equipment?.Primary);
            }
            _equipmentCount = _queue.Count;
            // def 列表不受队列上限影响，必须总是收集。
            CollectDefs();
            // 地面/容器里的武器：拾取、开箱不再首见合成。
            if (map.listerThings != null)
            {
                foreach (var thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Weapon))
                {
                    AddWeapon(thing as ThingWithComps);
                }
            }
        }

        private static bool CollectNewMapWeapons(Map map)
        {
            int before = _queue.Count;
            if (map == null)
            {
                return false;
            }

            foreach (var pawn in map.mapPawns.AllPawnsSpawned)
            {
                AddWeapon(pawn?.equipment?.Primary);
            }

            if (map.listerThings != null)
            {
                foreach (var thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Weapon))
                {
                    AddWeapon(thing as ThingWithComps);
                }
            }

            return _queue.Count > before;
        }

        private static void CollectDefs()
        {
            _defProfiles.Clear();
            _defIsCannon.Clear();
            var seen = new HashSet<string>();
            foreach (var def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def == null || !TWLK_WeaponUiIcons.Supports(def)) continue;
                var props = def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
                string profile = props != null
                    ? TWLK_WeaponAttachmentProfiles.Normalize(props.attachmentProfile)
                    : "Autocannon";
                if (string.IsNullOrEmpty(profile) || !seen.Add(profile)) continue;
                _defProfiles.Add(profile);
                _defIsCannon.Add(props == null);
            }
        }

        private static void AddWeapon(ThingWithComps weapon)
        {
            if (weapon == null || weapon.Destroyed || !TWLK_WeaponUiIcons.Supports(weapon.def))
                return;
            if (_warmedThingIds.Contains(weapon.thingIDNumber)) return;
            if (!_seen.Add(weapon.thingIDNumber)) return;
            _queue.Add(weapon);
        }

        internal static void NotifyWeaponAdded(ThingWithComps weapon)
        {
            if (weapon == null || weapon.Destroyed || !TWLK_WeaponUiIcons.Supports(weapon.def))
            {
                return;
            }

            if (_map == null || _map != weapon.MapHeld || Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            AddWeapon(weapon);
            if (_completed && _queue.Count > 0)
            {
                _completed = false;
                _active = true;
                _index = 0;
                _restFrames = 0;
            }
        }

        private static void Complete()
        {
            _active = false;
            _completed = true;
            _queue.Clear();
            _seen.Clear();
            _defProfiles.Clear();
            _defIsCannon.Clear();
            _index = 0;
            _defIndex = 0;
            _equipmentCount = 0;
            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            _nextSupplementalScanTick = ticksGame + 1;
            _settlingScanUntilTick = ticksGame + SettlingScanTicks;
        }

        private static void Reset(Map map)
        {
            _map = map;
            _active = false;
            _completed = false;
            _queue.Clear();
            _seen.Clear();
            _warmedThingIds.Clear();
            _defProfiles.Clear();
            _defIsCannon.Clear();
            _index = 0;
            _defIndex = 0;
            _restFrames = 0;
            _startTick = Find.TickManager?.TicksGame ?? -1;
            _nextSupplementalScanTick = -1;
            _settlingScanUntilTick = -1;
        }
    }
}
