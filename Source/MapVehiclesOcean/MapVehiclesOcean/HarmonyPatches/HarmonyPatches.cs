using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SmashTools;
using UnityEngine;
using VehicleMapFramework;
using VehicleMapFramework.VMF_HarmonyPatches;
using Vehicles;
using Vehicles.World;
using Verse;
using Verse.AI;

namespace MapVehiclesOcean.HarmonyPatches;

[HarmonyPatch(typeof(WaterBodyTracker), nameof(WaterBodyTracker.TryGetWaterBodyAt))]
public static class Patch_WaterBodyTracker_TryGetWaterBodyAt
{
	public static bool Initialize { private get; set; }
	
  public static bool Prefix(Map ___map, IntVec3 c, ref WaterBody body, ref bool __result)
  {
	  if (Initialize)
		  return true;
	  
    if (___map.IsVehicleMapOf(out var vehicle) && vehicle.Spawned)
    {
      var c2 = c.ToBaseMapCoord(vehicle);
      var map = vehicle.Map;
      __result = map.waterBodyTracker.TryGetWaterBodyAt(c2, out body);
      return false;
    }

    return true;
  }
}

[HarmonyPatch(typeof(WaterBody), nameof(WaterBody.Size), MethodType.Getter)]
public static class Patch_WaterBody_Size
{
  private const int OceanTileWaterSize = 10000;
  
  public static void Postfix(Map ___map, ref int __result)
  {
    if (___map.IsVehicleMap) __result = OceanTileWaterSize;
  }
}

// 島タイルでCampした時用
[HarmonyPatch(typeof(EnterMapUtilityVehicles), nameof(EnterMapUtilityVehicles.EnterMap))]
public static class Patch_EnterMapUtilityVehicles_EnterMap
{
  public static void Prefix(VehicleCaravan caravan, Map map, ref EnterMapUtilityVehicles.SpawnParams spawnParams)
  {
    if ((map?.Tile.Tile?.Mutators?.Any(def => def == MVO_DefOf.MVO_Island) ?? false) ||
        map is not { Biome.isWaterBiome: true } &&
        caravan.Vehicles.Any(v => v.VehicleDef.type == VehicleType.Sea))
    {
      spawnParams.enterMode = CaravanEnterMode.Edge;
    }
  }
}

// SCOSからのパッチだとインライン化の可能性あり
[HarmonyPatch(typeof(Pawn), nameof(Pawn.Swimming), MethodType.Getter)]
public static class Patch_Pawn_Swimming
{
  public static void Postfix(Pawn __instance, ref bool __result)
  {
    if (__result) return;
    if (__instance.Spawned)
    {
      var terrain = __instance.Position.GetTerrain(__instance.Map);
      __result = terrain == MVO_DefOf.MVO_WaterDeepPassable || terrain == MVO_DefOf.MVO_WaterOceanDeepPassable;
    }
  }
}

// VFのレイダーパッチにより車両の端でExit判定を行えるようになっているが、IsExitCellはMapUsesExitGridチェックを使用するため
// 非プレイヤー派閥のチェックに向かない。マップ端からの距離による簡易チェックを行う
[HarmonyPatch(typeof(JobDriver_Goto), "MakeNewToils")]
public static class Patch_JobDriver_Goto_MakeNewToils
{
  public static IEnumerable<Toil> Postfix(IEnumerable<Toil> values, JobDriver_Goto __instance)
  {
    foreach (var toil in values) yield return toil;
    yield return Toils_General.Do(() =>
    {
      if (__instance is { pawn: VehiclePawn { Spawned: true} vehicle, job.exitMapOnArrival: true })
      {
        var vehicleDef = vehicle.VehicleDef;
        var largestSize = Mathf.Max(vehicleDef.Size.x, vehicleDef.Size.z);
        var even = largestSize % 2 == 0;
        var padding = Mathf.CeilToInt(largestSize / 2f);
        if (even) padding++;
        var rot = CellRect.WholeMap(vehicle.Map).GetClosestEdge(vehicle.Position);
        if (vehicle.PawnOccupiedCells(vehicle.Position, rot).Corners.Any(cell =>
              cell.CloseToEdge(vehicle.Map, padding)))
        {
          PathingHelper.ExitMapForVehicle(vehicle, __instance.job);
        }
      }
    });
  }
}

[HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
public static class Patch_MapGenerator_GenerateMap
{
  public static void Prefix(MapParent parent, ref MapGeneratorDef mapGenerator)
  {
	  if (parent is { Tile.Tile.WaterCovered: true } &&
	      (parent.Biome == BiomeDefOf.Ocean || parent.Biome == BiomeDefOf.Lake) &&
	      (mapGenerator == MapGeneratorDefOf.Encounter || mapGenerator == MapGeneratorDefOf.Base_Player))
		  mapGenerator = MVO_DefOf.MVO_MapGeneratorSea;
  }
}

[HarmonyPatch(typeof(ShipJob_Arrive), nameof(ShipJob_Arrive.TryStart))]
public static class Patch_ShipJob_Arrive_TryStart
{
	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		return PatchHelper.CreateCodeMatcherFast(instructions)
			.MatchStartForward(new CodeMatch(OpCodes.Isinst, typeof(PocketMapParent)))
			.InsertAfter(((Delegate)SourceMapIsNotSea).Method.CallInstruction)
			.InstructionEnumeration();
	}

	private static PocketMapParent SourceMapIsNotSea(PocketMapParent pocketMapParent)
	{
		return pocketMapParent?.sourceMap?.generatorDef == MVO_DefOf.MVO_MapGeneratorSea
			? null
			: pocketMapParent;
	}
}

[HarmonyPatch(typeof(SettleInEmptyTileUtility), nameof(SettleInEmptyTileUtility.SettleCommand))]
public static class Patch_SettleInEmptyTileUtility_SettleCommand
{
	[HarmonyInfix(typeof(TileFinder), nameof(TileFinder.IsValidTileForNewSettlement))]
	public static void Postfix(PlanetTile tile, StringBuilder reason, bool forGravship, ref bool __result)
	{
		if (__result || forGravship || tile.Tile is not { WaterCovered: true })
			return;

		var biome = tile.Tile.PrimaryBiome;
		var canBuildBase = biome.canBuildBase;
		biome.canBuildBase = true;
		reason?.Clear();
		try
		{
			__result = TileFinder.IsValidTileForNewSettlement(tile, reason);
		}
		finally
		{
			biome.canBuildBase = canBuildBase;
		}
	}
}

[HarmonyPatch("VEF.Maps.VanillaExpandedFramework_MapGenerator_GenerateMap_Patch", "DoMapSpawns")]
public static class Patch_VanillaExpandedFramework_MapGenerator_GenerateMap_Patch_DoMapSpawns
{
	private static bool Prepare() => ModsConfig.IsActive("OskarPotocki.VanillaFactionsExpanded.Core");
	
	public static bool Prefix(Map map) => map.generatorDef != MVO_DefOf.MVO_MapGeneratorSea;
}