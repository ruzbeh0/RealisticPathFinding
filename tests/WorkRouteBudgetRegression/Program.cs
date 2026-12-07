using RealisticPathFinding.Utils;
int checks=0;void Check(bool b,string why){if(!b)throw new Exception(why);checks++;}
foreach(float cost in new[]{0f,-1f,1f,6000f,8000f,17000f,float.MaxValue})
{
 Check(WorkRouteBudgetPolicy.Apply(cost,false)==cost,"Other trip purposes retain their native allowance");
 float expected=WorkRouteBudgetPolicy.BuildEnabled&&cost>0?(float)Math.Min((double)float.MaxValue,(double)cost*2):cost;
 Check(WorkRouteBudgetPolicy.Apply(cost,true)==expected,"Only enabled work trips receive boundedx2allowance");
}
foreach(float invalid in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
 Check(float.IsNaN(invalid)?float.IsNaN(WorkRouteBudgetPolicy.Apply(invalid,true)):WorkRouteBudgetPolicy.Apply(invalid,true)==invalid,"Nonfinite native sentinel preserved");
Console.WriteLine($"PASS {checks} work-route search allowance checks; trial-enabled={WorkRouteBudgetPolicy.BuildEnabled}. No route/movement/game jobs executed.");
