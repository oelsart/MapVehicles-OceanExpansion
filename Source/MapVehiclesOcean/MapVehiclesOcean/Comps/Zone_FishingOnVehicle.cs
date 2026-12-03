using System.Reflection;
using HarmonyLib;
using RimWorld;
using VehicleMapFramework;
using Verse;
using Verse.AI;

namespace MapVehiclesOcean;

[StaticConstructorOnStartup]
public class Zone_FishingOnVehicle : Zone_Fishing
{
  private static readonly AccessTools.FieldRef<Zone_Fishing, bool> allowed =
    AccessTools.FieldRefAccess<Zone_Fishing, bool>("allowed");

  private static readonly MethodInfo SuppressFor;

  static Zone_FishingOnVehicle()
  {
	  if (ModCompat.PerspectiveShift)
	  {
		  SuppressFor = AccessTools.Method("PerspectiveShift.VanillaFishingSuppression:SuppressFor");
		  if (SuppressFor is null)
			  Log.Error("[MapVehiclesOcean] Failed to find PerspectiveShift.VanillaFishingSuppression:SuppressFor method.");
	  }
  }
  
  public Zone_FishingOnVehicle()
  {
  }

  public Zone_FishingOnVehicle(ZoneManager zoneManager) : base(zoneManager)
  {
  }

  private bool OverTargetPopulation => Map.TileInfo.MaxFishPopulation > 0.0 && cells.Count != 0 &&
                                       FishType != WaterBodyType.None &&
                                       Map.waterBodyTracker.PopulationPercentAt(Cells[0]) > (double)targetPopulationPct;
  
  private bool UnderTargetResourceCount
  {
	  get
	  {
		  return repeatMode switch
		  {
			  FishRepeatMode.RepeatCount => repeatCount > 0,
			  FishRepeatMode.TargetCount => OwnedFishCount < targetCount,
			  FishRepeatMode.DoForever => true,
			  _ => OwnedFishCount < repeatCount
		  };
	  }
  }

  public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
  {
	  if (ModCompat.PerspectiveShift && SuppressFor?.Invoke(null, [selPawn]) is true)
			yield break;
	  
	  if (!ShouldFishNow)
	  {
		  if (!OverTargetPopulation)
		  {
			  yield return new FloatMenuOption(
				  "CannotFish".Translate().CapitalizeFirst() + ": " +
				  "FishingSpotUnderTargetPopulation".Translate().CapitalizeFirst(), null);
		  }
		  else if (!Allowed)
		  {
			  yield return new FloatMenuOption(
				  "CannotFish".Translate().CapitalizeFirst() + ": " + "ForbiddenLower".Translate().CapitalizeFirst(), null);
		  }
		  else if (!UnderTargetResourceCount)
		  {
			  yield return new FloatMenuOption(
				  "CannotFish".Translate().CapitalizeFirst() + ": " +
				  "FishingSpotOverTargetResourceCount".Translate().CapitalizeFirst(), null);
		  }
		  else if (PausedDueToResourceCount)
		  {
			  yield return new FloatMenuOption(
				  "CannotFish".Translate().CapitalizeFirst() + ": " + "Paused".Translate().CapitalizeFirst(), null);
		  }

		  yield break;
	  }

	  if (selPawn.Ideo != null &&
	      !new HistoryEvent(HistoryEventDefOf.SlaughteredFish, selPawn.Named(HistoryEventArgsNames.Doer))
		      .Notify_PawnAboutToDo_Job())
	  {
		  yield return new FloatMenuOption(
			  $"{"CannotFish".Translate().CapitalizeFirst()}: {"IdeoligionForbids".Translate()} {"Fishing".Translate()}",
			  null);
		  yield break;
	  }

	  if (selPawn.WorkTypeIsDisabled(WorkTypeDefOf.Fishing))
	  {
		  yield return new FloatMenuOption(
			  "CannotFish".Translate().CapitalizeFirst() + ": " +
			  "CannotPrioritizeWorkTypeDisabled".Translate(WorkTypeDefOf.Fishing.gerundLabel), null);
		  yield break;
	  }

	  if (!FishbleCells.Any())
	  {
		  yield return new FloatMenuOption(
			  "CannotFish".Translate().CapitalizeFirst() + ": " + "FishingSpotBlocked".Translate().CapitalizeFirst(), null);
		  yield break;
	  }

	  if (!selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
	  {
		  yield return new FloatMenuOption(
			  "CannotFish".Translate().CapitalizeFirst() + ": " +
			  "IncapableOfCapacity".Translate(PawnCapacityDefOf.Manipulation.label).CapitalizeFirst(), null);
		  yield break;
	  }

	  var cell = RandomFishableCell;
	  if (cell.IsValid && !cell.IsForbidden(selPawn) && selPawn.CanReserve(cell))
	  {
		  var spot = WorkGiver_Fish.BestStandSpotFor(selPawn, cell);
		  if (spot.IsValid && !spot.GetTerrain(Map).IsWater)
		  {
			  yield return new FloatMenuOption("PrioritizeGenericSimple".Translate("Fishing".Translate()),
				  () => { selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Fish, cell, spot), JobTag.Misc); });
			  yield break;
		  }
	  }

		if (cells.All(c => c.IsForbidden(selPawn)))
	  {
		  yield return new FloatMenuOption(
			  "CannotFish".Translate().CapitalizeFirst() + ": " +
			  "CannotPrioritizeForbiddenOutsideAllowedArea".Translate().CapitalizeFirst(), null);
	  }
  }

  public override IEnumerable<InspectTabBase> GetInspectTabs()
  {
    if (cells.Empty() || cells[0].GetWaterBody(Map) is null)
      yield break;

    foreach (var tab in base.GetInspectTabs())
      yield return tab;
  }

  public override IEnumerable<Gizmo> GetGizmos()
  {
    yield return new Command_Hide_ZoneFishing(this);
    yield return new Command_Toggle
    {
      defaultLabel = "CommandAllowFish".Translate(),
      defaultDesc = "CommandAllowFishDesc".Translate(),
      icon = TexCommand.ForbidOff,
      hotKey = KeyBindingDefOf.Command_ItemForbid,
      isActive = () => allowed(this),
      toggleAction = () => allowed(this) = !allowed(this)
    };
  }
}