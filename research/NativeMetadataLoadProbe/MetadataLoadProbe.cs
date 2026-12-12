using cAlgo.API;
using System;
[Robot(AccessRights=AccessRights.None,TimeZone=TimeZones.UTC)]
public class MetadataLoadProbe:Robot
{
    public MetadataLoadProbe()=>Console.WriteLine("MXM_METADATA_ROBOT_CONSTRUCTOR_OBSERVED");
    protected override void OnStart(){Console.WriteLine("MXM_METADATA_ONSTART_OBSERVED");Stop();}
    protected override double GetFitness(GetFitnessArgs args)=>double.MinValue;
}
