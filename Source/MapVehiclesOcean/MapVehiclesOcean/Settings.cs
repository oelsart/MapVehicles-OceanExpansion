using Verse;

namespace MapVehiclesOcean;

public class Settings : ModSettings
{
  public float hiddenIslandChance = Default.hiddenIslandChance;
  public float hiddenIslandDiscoveryChance = Default.hiddenIslandDiscoveryChance;

  public override void ExposeData()
  {
    Scribe_Values.Look(ref hiddenIslandChance, "hiddenIslandChance", Default.hiddenIslandChance);
    Scribe_Values.Look(ref hiddenIslandDiscoveryChance, "hiddenIslandDiscoveryChance",
      Default.hiddenIslandDiscoveryChance);
  }

  public void Reset()
  {
    hiddenIslandChance = Default.hiddenIslandChance;
    hiddenIslandDiscoveryChance = Default.hiddenIslandDiscoveryChance;
  }

  private static class Default
  {
    public const float hiddenIslandChance = 0.003f;
    public const float hiddenIslandDiscoveryChance = 0.5f;
  }
}