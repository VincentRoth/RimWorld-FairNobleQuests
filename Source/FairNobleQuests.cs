using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace FairNobleQuests
{
    [StaticConstructorOnStartup]
    public static class Startup
    {
        static Startup()
        {
            new Harmony("dibolic.fairnoblequests").PatchAll(typeof(Startup).Assembly);
        }
    }

    // When a quest needs a noble as its asker, vanilla draws among all the existing nobles of the world: the faction
    // with the most nobles gets nearly all the quests, and from 10 nobles on no new one is ever generated.
    // Here the faction is drawn first, then a noble of that faction, existing or generated, by the vanilla rules.
    public static class NobleAsker
    {
        // Rejection sampling keeps the vanilla weights (hostileWeight...) without copying the vanilla faction filter.
        const int MaxDraws = 50;

        delegate bool TryFindFaction(QuestNode_GetPawn node, Slate slate, out Faction faction);
        delegate bool HasResearchedBedroom(QuestNode_GetPawn node, RoyalTitleDef title);

        static readonly TryFindFaction tryFindFaction = AccessTools.MethodDelegate<TryFindFaction>(
            AccessTools.Method(typeof(QuestNode_GetPawn), "TryFindFactionForPawnGeneration"));
        static readonly HasResearchedBedroom hasResearchedBedroom = AccessTools.MethodDelegate<HasResearchedBedroom>(
            AccessTools.Method(typeof(QuestNode_GetPawn), "PlayerHasResearchedBedroomRequirementsFor"));

        // Faction drawn for the QuestNode_GetPawn being run; null everywhere else (vanilla behaviour).
        public static Faction Chosen;
        public static FloatRange SeniorityRange;

        public static void Choose(QuestNode_GetPawn node, Slate slate)
        {
            Chosen = null;
            if (!node.mustHaveRoyalTitleInCurrentFaction.GetValue(slate) || !node.canGeneratePawn.GetValue(slate)
                || node.mustHaveNoFaction.GetValue(slate) || node.mustBeOfKind.GetValue(slate) != null)
                return;

            FloatRange range = node.seniorityRange.GetValue(slate);
            bool needsBedroom = node.requireResearchedBedroomFurnitureIfRoyal.GetValue(slate);
            for (int i = 0; i < MaxDraws; i++)
            {
                if (!tryFindFaction(node, slate, out Faction faction))
                    return;
                if (!CanProvideNoble(node, faction, range, needsBedroom))
                    continue;
                SeniorityRange = range;
                Chosen = faction;
                return;
            }
        }

        // Vanilla fails when it generates a noble for a faction without any title in the requested range.
        static bool CanProvideNoble(QuestNode_GetPawn node, Faction faction, FloatRange range, bool needsBedroom)
        {
            return faction.def.RoyalTitlesAllInSeniorityOrderForReading.Any(t =>
                t.commonality > 0f && InRange(t, range) && (!needsBedroom || hasResearchedBedroom(node, t)));
        }

        static bool InRange(RoyalTitleDef title, FloatRange range)
        {
            return range.max <= 0f || range.IncludesEpsilon(title.seniority);
        }

        // Vanilla takes any humanlike kind of the game when no PawnKindDef has the drawn title (common with modded
        // titles). Take a noble of the same faction instead: the title itself is imposed by the generation request.
        public static PawnKindDef FallbackKind(IEnumerable<PawnKindDef> anyHumanlike)
        {
            Faction faction = Chosen;
            if (faction == null)
                return anyHumanlike.RandomElement();

            List<RoyalTitleDef> titles = faction.def.RoyalTitlesAllInSeniorityOrderForReading;
            if (DefDatabase<PawnKindDef>.AllDefsListForReading.Where(k => k.titleRequired != null
                    && k.RaceProps.Humanlike && k.defaultFactionDef == faction.def
                    && titles.Contains(k.titleRequired) && InRange(k.titleRequired, SeniorityRange))
                .TryRandomElement(out PawnKindDef kind))
                return kind;
            return faction.RandomPawnKind() ?? anyHumanlike.RandomElement();
        }
    }

    [HarmonyPatch(typeof(QuestNode_GetPawn), "RunInt")]
    public static class QuestNode_GetPawn_RunInt_Patch
    {
        static void Prefix(QuestNode_GetPawn __instance) => NobleAsker.Choose(__instance, QuestGen.slate);

        // A finalizer also runs after an exception: the choice never leaks to another quest.
        static void Finalizer() => NobleAsker.Chosen = null;
    }

    [HarmonyPatch(typeof(QuestNode_GetPawn), "ExistingUsablePawns")]
    public static class QuestNode_GetPawn_ExistingUsablePawns_Patch
    {
        static void Postfix(ref IEnumerable<Pawn> __result)
        {
            Faction faction = NobleAsker.Chosen;
            if (faction != null)
                __result = __result.Where(p => p.Faction == faction);
        }
    }

    [HarmonyPatch(typeof(QuestNode_GetPawn), "TryFindFactionForPawnGeneration")]
    public static class QuestNode_GetPawn_TryFindFactionForPawnGeneration_Patch
    {
        static bool Prefix(ref Faction faction, ref bool __result)
        {
            if (NobleAsker.Chosen == null)
                return true;
            faction = NobleAsker.Chosen;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(QuestNode_GetPawn), "GeneratePawn")]
    public static class QuestNode_GetPawn_GeneratePawn_Patch
    {
        static readonly MethodInfo Replacement = AccessTools.Method(typeof(NobleAsker), nameof(NobleAsker.FallbackKind));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            bool patched = false;
            foreach (var ci in instructions)
            {
                if (ci.operand is MethodInfo m && m.Name == nameof(GenCollection.RandomElement)
                    && m.DeclaringType == typeof(GenCollection) && m.ReturnType == typeof(PawnKindDef))
                {
                    ci.opcode = OpCodes.Call;
                    ci.operand = Replacement;
                    patched = true;
                }
                yield return ci;
            }
            if (!patched)
                Log.Warning("[FairNobleQuests] Fallback pawn kind not found in QuestNode_GetPawn.GeneratePawn: vanilla fallback kept.");
        }
    }
}
