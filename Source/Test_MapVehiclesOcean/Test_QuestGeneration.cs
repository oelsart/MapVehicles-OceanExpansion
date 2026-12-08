using System.Collections;
using DevTools.Testing;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine.Assertions;
using Verse;

namespace MapVehiclesOcean.Test;

[TestFixture(TestType.Playing)]
[TestCategory("Quests")]
internal sealed class Test_QuestGeneration
{
	private const string PackageId = "oels.mapvehicles.oceanexpansion";

	private static bool IsRootQuest(QuestScriptDef def) => def.IsRootAny;

	[Test]
	[WarningsAllowed(@"^Scatterer RimWorld\.GenStep_ScatterAncientLandingPad from def AncientLandingPad could not find cell to generate at\.$")]
	public IEnumerator GenerateQuestAndSiteMap(
		[DefsSource(typeof(Test_QuestGeneration), nameof(IsRootQuest), PackageId)] QuestScriptDef def)
	{
		var map = Find.CurrentMap;
		Assert.IsNotNull(map, "A player map is required to generate quests.");
		var manager = Find.World.GetComponent<HiddenIslandManager>();
		Assert.IsNotNull(manager);
		var originalSpecialTile = manager.SpecialIslandTile;
		var surface = Find.WorldGrid.Surface;
		var hiddenTiles = manager.HiddenIslandTileIDs(surface);
		var originalHiddenTiles = hiddenTiles == null ? null : new HashSet<int>(hiddenTiles);
		// The Island discovers its tile during quest generation, before its site is spawned.
		var tileStates = surface.Tiles.ToDictionary(t => t.tile, t => new TileState(t));
		var originalMaps = new HashSet<Map>(Current.Game.Maps);
		var originalWorldObjects = new HashSet<WorldObject>(Find.WorldObjects.AllWorldObjects);
		var originalQuests = new HashSet<Quest>(Find.QuestManager.QuestsListForReading);
		Pawn createdWorker = null;
		var discoveredTile = PlanetTile.Invalid;

		try
		{
			var worker = PawnsFinder.AllMaps_FreeColonists.FirstOrDefault();
			if (worker == null)
			{
				createdWorker = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
				GenSpawn.Spawn(createdWorker, CellFinder.RandomClosewalkCellNear(map.Center, map, 10), map);
				worker = createdWorker;
			}
			var controlDeadline = UnityEngine.Time.realtimeSinceStartup + 30f;
			while (!Current.Game.PlayerHasControl && UnityEngine.Time.realtimeSinceStartup < controlDeadline)
				yield return null;
			Assert.IsTrue(Current.Game.PlayerHasControl, "The test game did not give the player control.");
			using var pause = new PausedGameTime();
			var slate = new Slate();
			slate.Set("map", map);
			slate.Set("worker", worker);
			slate.Set("points", 1000f);
			slate.Set("siteDistRange", new IntRange(1, 100));

			if (def == MVO_DefOf.MVO_DesertedIsland)
			{
				var candidate = surface.Tiles.FirstOrDefault(t =>
					t.PrimaryBiome == BiomeDefOf.Ocean && !Find.WorldObjects.AnyWorldObjectAt(t.tile));
				Assert.IsNotNull(candidate, "No unoccupied ocean tile is available for the deserted island.");
				discoveredTile = candidate.tile;
				manager.DiscoverHiddenIsland(discoveredTile);
				slate.Set("siteTile", discoveredTile);
			}

			Assert.IsTrue(def.CanRun(slate, map), $"{def.defName} cannot run in the generated test world.");
			var isScannerQuest = DefDatabase<ThingDef>.AllDefsListForReading.Any(thingDef =>
				thingDef.GetCompProperties<CompProperties_CrowsNest>()?.questWeights?.Any(weight => weight.quest == def) == true);
			var extensions = MVO_DefOf.MVO_Maritime.modExtensions;
			Quest quest;
			try
			{
				if (isScannerQuest)
					MVO_DefOf.MVO_Maritime.modExtensions = null;
				quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
			}
			finally
			{
				MVO_DefOf.MVO_Maritime.modExtensions = extensions;
			}
			Assert.IsNotNull(quest, $"{def.defName} did not generate a quest.");
			Assert.AreEqual(def, quest.root);
			Assert.IsFalse(quest.name.NullOrEmpty(), $"{def.defName} has no generated name.");
			Assert.IsFalse(quest.description.NullOrEmpty(), $"{def.defName} has no generated description.");

			if (quest.State == QuestState.NotYetAccepted)
			{
				foreach (var choice in quest.PartsListForReading.OfType<QuestPart_Choice>().ToList())
					if (choice.choices.Count >= 2)
						choice.Choose(choice.choices[0]);
				quest.Accept(worker);
			}

			if (def == MVO_DefOf.MVO_TheIsland)
			{
				var counter = quest.PartsListForReading.OfType<QuestPart_CountPass>().Single();
				for (var i = 0; i < 4; i++)
					Find.SignalManager.SendSignal(new Signal(counter.inSignal));
			}

			var sites = quest.PartsListForReading.OfType<QuestPart_SpawnWorldObject>()
				.Select(part => part.worldObject).OfType<Site>().ToList();
			Assert.IsTrue(sites.Count > 0, $"{def.defName} did not create a site.");
			foreach (var site in sites)
			{
				Assert.IsTrue(site.Spawned, $"{def.defName} did not spawn its site.");
				Assert.IsNull(site.Map, $"{def.defName}'s site already has a map.");
				Map siteMap = null;
				Exception generationError = null;
				var finished = false;
				// A synchronous long event must not wait for a window in headless mode.
				LongEventHandler.QueueLongEvent(
					() => siteMap = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.PreferredMapSize, null),
					null, false,
					ex => { generationError = ex; finished = true; },
					callback: () => finished = true);
				while (!finished)
					yield return null;
				if (generationError != null)
					throw new InvalidOperationException($"Failed to generate {def.defName}'s site map.", generationError);
				Assert.IsNotNull(siteMap, $"{def.defName} failed to generate its site map.");
				Assert.AreEqual(site, siteMap.Parent);
				Assert.IsTrue(Current.Game.Maps.Contains(siteMap));
				if (def == MVO_DefOf.MVO_TheIsland)
				{
					finished = false;
					LongEventHandler.QueueLongEvent(
						() => GenerateDungeonMap(quest, siteMap), null, false,
						ex => { generationError = ex; finished = true; },
						callback: () => finished = true);
					while (!finished)
						yield return null;
					if (generationError != null)
						throw new InvalidOperationException("Failed to generate the dungeon map.", generationError);
				}
			}
		}
		finally
		{
			foreach (var pocketMap in Current.Game.Maps.Where(m => !originalMaps.Contains(m) && m.IsPocketMap).ToList())
				PocketMapUtility.DestroyPocketMap(pocketMap);
			foreach (var generatedMap in Current.Game.Maps.Where(m => !originalMaps.Contains(m)).ToList())
				Current.Game.DeinitAndRemoveMap(generatedMap, false);
			foreach (var generatedQuest in Find.QuestManager.QuestsListForReading
				         .Where(q => !originalQuests.Contains(q)).ToList())
			{
				if (!generatedQuest.Historical)
					generatedQuest.End(QuestEndOutcome.Unknown, false, false);
				Find.QuestManager.Remove(generatedQuest);
			}
			foreach (var worldObject in Find.WorldObjects.AllWorldObjects
				         .Where(o => !originalWorldObjects.Contains(o)).ToList())
				if (!worldObject.Destroyed)
					worldObject.Destroy();

			var specialTile = manager.SpecialIslandTile;
			if (specialTile.Valid && specialTile != originalSpecialTile && tileStates.TryGetValue(specialTile, out var specialState))
				specialState.Restore(specialTile);
			if (discoveredTile.Valid && tileStates.TryGetValue(discoveredTile, out var discoveredState))
				discoveredState.Restore(discoveredTile);
			manager.SpecialIslandTile = originalSpecialTile;
			if (hiddenTiles != null)
			{
				hiddenTiles.Clear();
				hiddenTiles.UnionWith(originalHiddenTiles);
			}
			if (createdWorker is { Destroyed: false })
				createdWorker.Destroy();
		}
	}

	private sealed class PausedGameTime : IDisposable
	{
		private readonly TickManager tickManager = Find.TickManager;
		private readonly TimeSpeed previousSpeed;

		public PausedGameTime()
		{
			previousSpeed = tickManager.CurTimeSpeed;
			// Empty site maps can be removed between the long-event callback and the next test frame.
			tickManager.CurTimeSpeed = TimeSpeed.Paused;
			Assert.AreEqual(TimeSpeed.Paused, tickManager.CurTimeSpeed);
		}

		public void Dispose() => tickManager.CurTimeSpeed = previousSpeed;
	}

	private static void GenerateDungeonMap(Quest quest, Map siteMap)
	{
		var trials = quest.PartsListForReading.OfType<QuestPart_PassAll>()
			.Single(part => part.outSignal == $"Quest{quest.id}.AllTrialPassed");
		Assert.AreEqual(4, trials.inSignals.Count);
		foreach (var signal in trials.inSignals)
			Find.SignalManager.SendSignal(new Signal(signal));

		var stairs = siteMap.listerThings.ThingsOfDef(MVO_DefOf.MVO_DungeonStairDown)
			.OfType<MapPortal>().SingleOrDefault();
		Assert.IsNotNull(stairs, "Completing the trials did not spawn the dungeon entrance.");
		var dungeon = stairs!.GetOtherMap();
		Assert.IsNotNull(dungeon, "The dungeon entrance did not generate a pocket map.");
		Assert.IsTrue(dungeon.IsPocketMap);
		Assert.AreEqual(stairs.def.portal.pocketMapGenerator, dungeon.generatorDef);
		Assert.IsTrue(dungeon.listerThings.ThingsOfDef(MVO_DefOf.MVO_DungeonBook).Any(),
			"The generated dungeon does not contain its quest book.");
	}

	private sealed class TileState(Tile tile)
	{
		private readonly BiomeDef biome = tile.PrimaryBiome;
		private readonly float elevation = tile.elevation;
		private readonly List<TileMutatorDef> mutators = tile.mutatorsNullable?.ToList();
		private readonly Landmark landmark = tile.Landmark;

		public void Restore(PlanetTile tile)
		{
			tile.Tile.PrimaryBiome = biome;
			tile.Tile.elevation = elevation;
			tile.Tile.mutatorsNullable = mutators;
			Find.World.landmarks.RemoveLandmark(tile);
			if (landmark != null)
				Find.World.landmarks[tile] = landmark;
			Find.World.renderer.GetLayer<WorldDrawLayer_Terrain>(tile.Layer).SetDirty();
		}
	}
}
