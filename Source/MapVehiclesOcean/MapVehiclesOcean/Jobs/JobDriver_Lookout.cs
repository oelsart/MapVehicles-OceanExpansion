using RimWorld;
using UnityEngine;
using VehicleMapFramework;
using Verse;
using Verse.AI;

namespace MapVehiclesOcean;

public class JobDriver_Lookout : JobDriver_OperateScanner, IBodyOffsetJobDriver
{
  public override Vector3 ForcedBodyOffset
  {
    get
    {
      if (!OnLastToil) return Vector3.zero;
      var comp = job.targetA.Thing?.TryGetComp<CompAdditionalGraphicsChildByParent>();
      if (comp?.parentThing is null) return Vector3.zero;
      var rot = comp.parentThing.BaseRotationVehicleDraw();
      var offset = comp.Props.graphicsByParent[comp.parentThing.def][0].DrawOffsetForRot(rot);
      if (!rot.IsHorizontal) offset.z += 0.15f;
      if (comp.parentThing.IsOnNonFocusedVehicleMapOf(out var vehicle))
      {
        offset = offset.RotatedBy(-vehicle.FullAngle - vehicle.Angle + vehicle.Transform.rotation);
      }

      return offset + new Vector3(0f, 0f, 1.35f);
    }
  }

  float IBodyOffsetJobDriver.PawnDrawPosOffset_Y => 0.32f;

  float IBodyOffsetJobDriver.PawnBodyAngleOffset =>
	  OnLastToil && pawn.IsOnVehicleMapOf(out var vehicle) ? vehicle.ExtraAngle : 0f;

  protected override IEnumerable<Toil> MakeNewToils()
  {
    var scannerComp = job.targetA.Thing.TryGetComp<CompScanner>();
    _ = base.MakeNewToils();
    yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
    var work = ToilMaker.MakeToil();
    work.tickAction = () =>
    {
      var actor = work.actor;
      scannerComp.Used(actor);
    };
    work.AddFailCondition(() => !scannerComp.CanUseNow);
    work.defaultCompleteMode = ToilCompleteMode.Never;
    work.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
    yield return work;
  }
}