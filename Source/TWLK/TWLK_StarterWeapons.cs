using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Small functional component: presentation remains owned by the existing
    // reserved presentation component. No attachment or global research changes.
    public class CompProperties_TWLK_StarterWeapon : CompProperties
    {
        public int magazineCapacity = 6;
        public float reloadTimeSeconds = 3f;
        public float idleReloadSeconds = 20f;
        public TWLK_AmmoDef basicAmmo;
        public List<TWLK_AmmoDef> compatibleAmmoDefs;
        public TWLK_AmmoCaliberDef ammoCaliber;

        public CompProperties_TWLK_StarterWeapon()
        {
            compClass = typeof(Comp_TWLK_StarterWeapon);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            foreach (string error in TWLK_AmmoValidation.WeaponErrors(parentDef, compatibleAmmoDefs, ammoCaliber)) yield return error;
            if (magazineCapacity < 1 || reloadTimeSeconds <= 0f || idleReloadSeconds < 0f)
                yield return "[TWLK] Invalid starter weapon magazine/reload settings: " + parentDef.defName;
            if (basicAmmo == null || compatibleAmmoDefs == null || !compatibleAmmoDefs.Contains(basicAmmo))
                yield return "[TWLK] Starter weapon basic ammo must be in compatibleAmmoDefs: " + parentDef.defName;
        }
    }

    public class Comp_TWLK_StarterWeapon : ThingComp, ITWLK_ReloadingAmmoWeapon,
        ITWLK_ShotAmmoConsumer, ITWLK_ProjectileProvider, ITWLK_EquippedWeaponTick
    {
        private CompProperties_TWLK_StarterWeapon Props => (CompProperties_TWLK_StarterWeapon)props;
        private int ammoCount = -1;
        private int reloadCompleteTick = -1;
        private int lastShotTick = -1;
        private TWLK_AmmoDef selectedAmmo;
        private Command_TWLK_AmmoSelect ammoCommand;
        private TWLK_DisablableCommand reloadCommand;
        private int commandAmmo = -2;
        private bool commandReloading;
        private TWLK_AmmoDef commandType;

        public int MagazineCapacity => Mathf.Max(1, Props.magazineCapacity);
        public int AmmoCount { get { RefreshState(); return ammoCount; } }
        public bool IsReloading { get { RefreshState(); return reloadCompleteTick >= 0; } }
        public TWLK_AmmoDef CurrentAmmo { get { EnsureAmmo(); return selectedAmmo; } }
        public IEnumerable<TWLK_AmmoDef> AvailableAmmo => Props.compatibleAmmoDefs?.Where(IsCompatible) ?? Enumerable.Empty<TWLK_AmmoDef>();
        public ThingDef ProjectileForAmmo(TWLK_AmmoDef ammo) => Props.ammoCaliber?.ProjectileFor(ammo);
        ThingDef ITWLK_ProjectileProvider.CurrentProjectile => ProjectileForAmmo(CurrentAmmo);
        bool ITWLK_ShotAmmoConsumer.HasAmmo
        {
            get
            {
                RefreshState();
                EnsureAmmo();
                if (ammoCount == 0 && reloadCompleteTick < 0) StartReload();
                return reloadCompleteTick < 0 && ammoCount > 0 && selectedAmmo != null;
            }
        }

        public override void Initialize(CompProperties properties)
        {
            base.Initialize(properties);
            ammoCount = MagazineCapacity;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref ammoCount, "TWLK_starterAmmo", -1);
            Scribe_Values.Look(ref reloadCompleteTick, "TWLK_starterReloadTick", -1);
            Scribe_Values.Look(ref lastShotTick, "TWLK_starterLastShotTick", -1);
            Scribe_Defs.Look(ref selectedAmmo, "TWLK_starterAmmoType");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ammoCount = ammoCount < 0 ? MagazineCapacity : Mathf.Clamp(ammoCount, 0, MagazineCapacity);
                EnsureAmmo();
            }
        }

        private bool IsCompatible(TWLK_AmmoDef ammo) => ammo != null &&
            Props.compatibleAmmoDefs != null && Props.compatibleAmmoDefs.Contains(ammo) &&
            (ammo == Props.basicAmmo || ammo.IsUnlocked) && ProjectileForAmmo(ammo) != null;

        private void EnsureAmmo()
        {
            if (IsCompatible(selectedAmmo)) return;
            TWLK_AmmoDef fallback = Props.compatibleAmmoDefs?.FirstOrDefault(IsCompatible);
            // A locked/removed saved specialty round must not become free loaded FMJ.
            if (selectedAmmo != null && selectedAmmo != fallback)
            {
                ammoCount = 0;
                reloadCompleteTick = -1;
            }
            selectedAmmo = fallback;
        }

        public bool TrySelectAmmo(TWLK_AmmoDef ammo)
        {
            if (!IsCompatible(ammo) || IsReloading || ammo == CurrentAmmo) return false;
            selectedAmmo = ammo;
            ammoCount = 0;
            StartReload();
            return true;
        }

        void ITWLK_ShotAmmoConsumer.NotifySuccessfulShot()
        {
            RefreshState();
            if (ammoCount <= 0 || reloadCompleteTick >= 0) return;
            ammoCount--;
            lastShotTick = Find.TickManager?.TicksGame ?? -1;
            if (ammoCount == 0) StartReload();
        }

        void ITWLK_EquippedWeaponTick.NotifyEquippedTick(Pawn wearer)
        {
            RefreshState();
            EnsureAmmo();
            if (reloadCompleteTick >= 0 || ammoCount >= MagazineCapacity || Find.TickManager == null) return;
            if (ammoCount == 0 || (lastShotTick >= 0 && Props.idleReloadSeconds > 0f &&
                Find.TickManager.TicksGame - lastShotTick >= Props.idleReloadSeconds * 60f)) StartReload();
        }

        public void StartReload()
        {
            RefreshState();
            EnsureAmmo();
            if (reloadCompleteTick >= 0 || ammoCount >= MagazineCapacity || selectedAmmo == null || Find.TickManager == null) return;
            reloadCompleteTick = Find.TickManager.TicksGame + Mathf.Max(1, Mathf.RoundToInt(Props.reloadTimeSeconds * 60f));
        }

        private void RefreshState()
        {
            if (ammoCount < 0) ammoCount = MagazineCapacity;
            if (reloadCompleteTick >= 0 && Find.TickManager != null && Find.TickManager.TicksGame >= reloadCompleteTick)
            {
                ammoCount = MagazineCapacity;
                reloadCompleteTick = -1;
            }
        }

        public IEnumerable<Gizmo> EquippedGizmos
        {
            get
            {
                RefreshState();
                EnsureAmmo();
                if (ammoCommand == null) ammoCommand = new Command_TWLK_AmmoSelect(this, parent, parent.LabelCap);
                if (reloadCommand == null) reloadCommand = new TWLK_DisablableCommand
                {
                    defaultDesc = TWLK_Translation.Format("TWLK_Command_RifleReloadDesc", Props.reloadTimeSeconds.ToString("0.#"), MagazineCapacity, Props.idleReloadSeconds.ToString("0.#")),
                    icon = TexCommand.DesirePower,
                    action = StartReload
                };
                bool reloading = reloadCompleteTick >= 0;
                if (commandAmmo != ammoCount || commandType != selectedAmmo || commandReloading != reloading)
                {
                    ammoCommand.RefreshAmmoState();
                    if (selectedAmmo == Props.basicAmmo) ammoCommand.defaultDesc += "\n\n" + TWLK_Translation.Get("TWLK_Starter_BaseAmmo");
                    commandAmmo = ammoCount;
                    commandType = selectedAmmo;
                    commandReloading = reloading;
                }
                string reason = reloading ? TWLK_Translation.Get("TWLK_Starter_Reloading") : null;
                ammoCommand.SetDisabledState(reloading, reason);
                reloadCommand.defaultLabel = TWLK_Translation.Get("TWLK_Starter_Reload");
                reloadCommand.SetDisabledState(reloading || ammoCount >= MagazineCapacity,
                    reason ?? TWLK_Translation.Get("TWLK_Starter_MagazineFull"));
                yield return ammoCommand;
                yield return reloadCommand;
            }
        }

        public override string CompInspectStringExtra()
        {
            string text = TWLK_Translation.Format("TWLK_Inspect_Ammo", AmmoCount, MagazineCapacity);
            if (IsReloading && Find.TickManager != null)
                text += TWLK_Translation.Format("TWLK_Inspect_Reloading", ((reloadCompleteTick - Find.TickManager.TicksGame) / 60f).ToString("0.0"));
            return text;
        }
    }
}
