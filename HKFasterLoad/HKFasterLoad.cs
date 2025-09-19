using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("hollowknight.mod.hkfasterload", "HK Faster Load", "1.0.0")]
public class HKFasterLoad : BaseUnityPlugin
{
    private void Awake()
    {
        Logger = base.Logger;
        Logger.LogInfo("Plugin loaded and initialized.");

        // Harmony.CreateAndPatchAll(typeof(HKFasterLoad), null);
        var harmony = new Harmony("hollowknight.mod.hkfasterload");
        harmony.PatchAll();
    }

    internal new static ManualLogSource Logger;
}

[HarmonyPatch]
public static class EnterScene_SkipSpecificWaits_Patch
{
    private static readonly float[] SKIP = { 0.4f, 0.165f };
    // private static readonly float[] SKIP = { 0.4f, 0.165f, 0.33f, 0.25f };

    // Use TargetMethod to dynamically find the state machine method
    [HarmonyTargetMethod]
    public static MethodBase TargetMethod()
    {
        var enterSceneMethod = typeof(HeroController).GetMethod(nameof(HeroController.EnterScene));
        if (enterSceneMethod == null)
        {
            Debug.LogError("EnterScene method not found");
            return null;
        }

        // Find the IteratorStateMachineAttribute to get the state machine type
        var stateMachineAttr = enterSceneMethod.GetCustomAttribute<IteratorStateMachineAttribute>();
        if (stateMachineAttr == null)
        {
            Debug.LogError("IteratorStateMachineAttribute not found on EnterScene method");
            return null;
        }

        // Get the MoveNext method from the state machine type
        var moveNextMethod = stateMachineAttr.StateMachineType.GetMethod("MoveNext",
            BindingFlags.NonPublic | BindingFlags.Instance);

        if (moveNextMethod == null)
        {
            Debug.LogError("MoveNext method not found in state machine");
            return null;
        }

        Debug.Log($"Targeting state machine method: {stateMachineAttr.StateMachineType.Name}::MoveNext");
        return moveNextMethod;
    }

    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = new List<CodeInstruction>(instructions);
        var wsCtor = AccessTools.Constructor(typeof(WaitForSeconds), new[] { typeof(float) });

        if (wsCtor == null)
        {
            Debug.LogError("WaitForSeconds constructor not found in transpiler");
            return instructions;
        }

        int patchCount = 0;

        // Work backwards to avoid index issues when removing instructions
        for (int i = list.Count - 1; i >= 1; i--)
        {
            if (list[i].opcode == OpCodes.Newobj &&
                list[i].operand != null &&
                list[i].operand.Equals(wsCtor))
            {
                int prev = i - 1;
                if (prev >= 0 &&
                    list[prev].opcode == OpCodes.Ldc_R4 &&
                    list[prev].operand is float f &&
                    SKIP.Contains(f))
                {
                    // Remove the float load and WaitForSeconds constructor
                    list.RemoveAt(i);     // Remove Newobj WaitForSeconds
                    list.RemoveAt(prev);  // Remove Ldc_R4 float value

                    // Insert ldnull instead (equivalent to yield return null)
                    list.Insert(prev, new CodeInstruction(OpCodes.Ldnull));

                    patchCount++;
                    Debug.Log($"Replaced WaitForSeconds({f}f) with null");
                }
            }
        }

        Debug.Log($"EnterScene transpiler applied {patchCount} patches");
        return list;
    }
}