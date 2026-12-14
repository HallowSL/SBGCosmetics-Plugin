using System;
using System.Linq;
using HarmonyLib;
using SBGCosmetics.Costume;
using UnityEngine;

namespace SBGCosmetics.Patches
{
    /// <summary>
    /// Diagnostics for the freeze bomb hitting the thrower while wearing a costume: logs where the game launches the
    /// bomb from (right-hand anchor + offset), its aim, and whether the costume had moved the hand anchor at that moment.
    /// </summary>
    [HarmonyPatch(typeof(PlayerInventory), "GetFreezeBombBombPosition")]
    internal static class FreezeBombPositionLog
    {
        private static void Postfix(PlayerInventory __instance, Vector3 __result)
        {
            try
            {
                var info = __instance.PlayerInfo;
                var hand = info != null ? info.RightHandEquipmentSwitcher : null;
                var ctrl = CostumeSystem.Active.FirstOrDefault(c => c != null && c.Switcher != null && info != null && c.Switcher.transform.IsChildOf(info.transform.root));
                var root = info != null ? info.transform.position : Vector3.zero;
                Plugin.Log.LogInfo($"[FreezeBomb] frame {Time.frameCount} launch {__result - root} (from the player), hand anchor {(hand != null ? (hand.transform.position - root).ToString() : "?")}" +
                                   $" local {(hand != null ? hand.transform.localPosition.ToString() : "?")}, costume {(ctrl != null && ctrl.HasCostume ? "on" : "off")}, anchor moved by costume: {(ctrl != null && ctrl.HeldItemsMoved)}");
            }
            catch (Exception e) { Plugin.Log.LogDebug("freeze log: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(PlayerInventory), "GetFreezeBombAimDirection")]
    internal static class FreezeBombAimLog
    {
        private static void Postfix(Vector3 __result)
        {
            Plugin.Log.LogInfo($"[FreezeBomb] frame {Time.frameCount} aim {__result} (pitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(__result, Vector3.up), __result, Vector3.Cross(Vector3.up, __result)):0.#}°)");
        }
    }
}
