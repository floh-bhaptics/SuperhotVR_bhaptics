using HarmonyLib;
using MelonLoader;
using MyBhapticsTactsuit;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

using Il2Cpp;

[assembly: MelonInfo(typeof(SuperhotVR_bhaptics.SuperhotVR_bhaptics), "SuperhotVR_bhaptics", SuperhotVR_bhaptics.SuperhotVR_bhaptics.ModVersion, "Florian Fahrenberger")]
[assembly: AssemblyVersion(SuperhotVR_bhaptics.SuperhotVR_bhaptics.ModVersion)]
[assembly: AssemblyFileVersion(SuperhotVR_bhaptics.SuperhotVR_bhaptics.ModVersion)]
[assembly: MelonGame("SUPERHOT_Team", "SUPERHOT_VR")]
// Patches are applied one by one in OnInitializeMelon, so a single missing method
// (game update) doesn't take all the other effects down with it.
[assembly: HarmonyDontPatchAll]

// Effects are based on SanghunK's original SUPERHOT VR bHaptics mod (used with his permission):
// https://github.com/SanghunK/bHapticsMods/tree/master/SUPERHOT_VR
// The current Il2Cpp version of the game is structured differently (picking/dropping/punching live on
// VRHandController / VRPunch now, there is no ShootingSystem anymore), so the hooks are new.

namespace SuperhotVR_bhaptics
{
    public class SuperhotVR_bhaptics : MelonMod
    {
        public const string ModVersion = "2.0.0";

        public static TactsuitVR tactsuitVr;

        // Guns whose Fire() override calls base.Fire() would play twice - remember when each gun last fired
        private static readonly Dictionary<IntPtr, float> lastShot = new Dictionary<IntPtr, float>();
        private const float ShotDedupSeconds = 0.05f;

        private static MelonPreferences_Entry<bool> logEvents;

        public override void OnInitializeMelon()
        {
            var category = MelonPreferences.CreateCategory("SuperhotVR_bhaptics");
            logEvents = category.CreateEntry("LogHapticEvents", false, "Log every played bHaptics event and what triggered it (for debugging)");
            TactsuitVR.LogEvents = logEvents.Value;

            // the startup heartbeat is played by TactsuitVR as soon as the bHaptics Player is connected
            tactsuitVr = new TactsuitVR();
            ApplyPatches();
        }

        private void ApplyPatches()
        {
            int ok = 0, failed = 0;
            foreach (Type type in typeof(SuperhotVR_bhaptics).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try
                {
                    HarmonyInstance.CreateClassProcessor(type).Patch();
                    ok++;
                }
                catch (Exception e)
                {
                    failed++;
                    LoggerInstance.Warning($"Could not apply {type.Name}: {e.Message}");
                }
            }
            LoggerInstance.Msg($"Applied {ok} patches, {failed} failed.");
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            lastShot.Clear();
            tactsuitVr.StopThreads();
        }

        #region Helpers

        // Log what triggered something (hook fired, filtered out, ...), only when logging is enabled
        public static void Debug(string msg)
        {
            if (TactsuitVR.LogEvents) MelonLogger.Msg("[hook] " + msg);
        }

        private enum Hand { None, Left, Right }

        private static Hand HandOf(VRHandController handController)
        {
            if (handController == null) return Hand.None;
            return handController.IsLeftHand ? Hand.Left : Hand.Right;
        }

        // Plays the arm pattern and the matching vest pattern, e.g. "Fire" -> Fire_L + Fire_Vest_L
        private static void PlayHand(string effect, Hand hand)
        {
            if (hand == Hand.None) return;
            string side = hand == Hand.Left ? "_L" : "_R";
            tactsuitVr.PlaybackHaptics(effect + side);
            tactsuitVr.PlaybackHaptics(effect + "_Vest" + side);
        }

        // Which of the player's hands holds this gun - Hand.None for enemy guns
        private static Hand HandHolding(Gun gun)
        {
            if (gun == null) return Hand.None;
            try
            {
                var hands = VRHandController.all;
                if (hands == null) return Hand.None;
                for (int i = 0; i < hands.Count; i++)
                {
                    var hand = hands[i];
                    var pickup = hand?.CurrentPickup;
                    if (pickup == null || !pickup.IsGunPickup) continue;
                    var held = pickup.Gun;
                    if (held != null && held.Pointer == gun.Pointer) return HandOf(hand);
                }
            }
            catch { }
            return Hand.None;
        }

        // true if this gun already fired within the last few frames
        private static bool AlreadyFired(Gun gun)
        {
            float now = Time.realtimeSinceStartup;
            if (lastShot.TryGetValue(gun.Pointer, out float last) && now - last < ShotDedupSeconds) return true;
            lastShot[gun.Pointer] = now;
            return false;
        }

        private static void GunShot(Gun gun, string effect)
        {
            if (gun == null) return;
            Hand hand = HandHolding(gun);
            if (hand == Hand.None) return;
            if (AlreadyFired(gun)) return;
            Debug($"{effect} with {hand} hand ({gun.name})");
            PlayHand(effect, hand);
        }

        #endregion

        #region Guns

        // Every gun type overrides Fire(), so all of them are patched (the Uzi has its own hook below).
        [HarmonyPatch]
        public class bhaptics_GunFire
        {
            [HarmonyTargetMethods]
            public static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (Type type in new Type[] { typeof(Gun), typeof(PistolGun), typeof(ShotGun), typeof(CrossbowGun), typeof(MachineGun) })
                {
                    var method = AccessTools.DeclaredMethod(type, "Fire");
                    if (method != null) yield return method;
                    else MelonLogger.Warning($"{type.Name}.Fire not found");
                }
            }

            [HarmonyPostfix]
            public static void Postfix(Gun __instance)
            {
                // the machine gun fires in series like the Uzi
                bool series = __instance != null && __instance.TryCast<MachineGun>() != null;
                GunShot(__instance, series ? "FireShort" : "Fire");
            }
        }

        [HarmonyPatch(typeof(UziGun), "ShootUziBullets")]
        public class bhaptics_ShootUziBullets
        {
            [HarmonyPostfix]
            public static void Postfix(UziGun __instance) => GunShot(__instance, "FireShort");
        }

        [HarmonyPatch(typeof(Gun), "FireNoAmmo")]
        public class bhaptics_FireNoAmmo
        {
            [HarmonyPostfix]
            public static void Postfix(Gun __instance) => GunShot(__instance, "FireEmpty");
        }

        #endregion

        #region Grabbing

        [HarmonyPatch(typeof(VRHandController), "PickupItem")]
        public class bhaptics_PickupItem
        {
            [HarmonyPrefix]
            public static void Prefix(VRHandController __instance, PickupProxy pickup)
            {
                if (__instance == null || pickup == null) return;
                if (pickup.CannotBePickedUpByPlayer) return;
                // already holding something: no new pickup
                if (__instance.CurrentPickup != null) return;
                try
                {
                    // no haptics while the headset is off
                    if (!MonoBehaviourSingleton<OmniVRMainScene>.Instance.IsHeadSetOnPlayersHead) return;
                }
                catch { }

                Hand hand = HandOf(__instance);
                Debug($"Grab with {hand} hand");
                PlayHand("Grab", hand);
            }
        }

        #endregion

        #region Punching

        // Looks for enemy body parts along the punch; __result are the ones that were hit.
        [HarmonyPatch(typeof(VRPunch), "SampleObjectsInRange")]
        public class bhaptics_PunchSample
        {
            [HarmonyPostfix]
            public static void Postfix(VRPunch __instance, float magnitude, Il2CppSystem.Collections.Generic.Dictionary<IBodyPart, Collider> __result)
            {
                if (__instance == null || __result == null || __result.Count == 0) return;
                // a slow hand touching an enemy isn't a punch
                if (magnitude < __instance._minSpeed) return;
                Hand hand = HandOf(__instance._controller);
                if (hand == Hand.None) return;
                // may run every frame - don't restart the pattern while it is still playing
                if (tactsuitVr.IsPlaying(hand == Hand.Left ? "Hit_L" : "Hit_R")) return;
                Debug($"Punch with {hand} hand (magnitude {magnitude:0.0}, min speed {__instance._minSpeed:0.0}, {__result.Count} parts)");
                PlayHand("Hit", hand);
            }
        }

        #endregion

        #region Player

        [HarmonyPatch(typeof(PlayerActionsVR), "Kill")]
        public class bhaptics_Kill
        {
            [HarmonyPrefix]
            public static void Prefix(PlayerActionsVR __instance)
            {
                // Kill() is called again while the death is already running
                if (__instance == null || __instance.IsDying) return;
                Debug("Player killed");
                tactsuitVr.StopAllHapticFeedback();
                tactsuitVr.PlaybackHaptics("Dying");
                tactsuitVr.PlaybackHaptics("Dying_Head");
            }
        }

        #endregion
    }
}