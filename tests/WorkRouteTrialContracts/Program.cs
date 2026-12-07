using Mono.Cecil;
using Mono.Cecil.Cil;
if(args.Length<2)throw new ArgumentException("Pass previous and trial RPF DLLs");
using var old=AssemblyDefinition.ReadAssembly(args[0]);using var fresh=AssemblyDefinition.ReadAssembly(args[1]);
IEnumerable<TypeDefinition> Types(TypeDefinition t)=>new[]{t}.Concat(t.NestedTypes.SelectMany(Types));
var allNew=fresh.MainModule.Types.SelectMany(Types).ToDictionary(t=>t.FullName);
var citizen=allNew["RealisticPathFinding.Systems.RPFTripNeededSystem/CitizenJob"];
var execute=citizen.Methods.Single(m=>m.Name=="Execute"&&m.HasBody&&m.IsPublic);
var code=execute.Body.Instructions.ToList();
var applies=code.Select((i,n)=>(i,n)).Where(x=>x.i.Operand is MethodReference m&&m.DeclaringType.FullName=="RealisticPathFinding.Utils.WorkRouteBudgetPolicy"&&m.Name=="Apply").ToArray();
if(args.Length==3&&args[2]=="dump")
{foreach(var call in applies)foreach(var i in code.Skip(call.n-14).Take(17))Console.WriteLine(i);return;}
int checks=0;void Check(bool b,string why){if(!b)throw new Exception(why);checks++;}
Check(applies.Length==2,"Exactly two work-budget adjustments in citizen path setup");
Check((bool)allNew["RealisticPathFinding.Utils.WorkRouteBudgetPolicy"].Fields.Single(f=>f.Name=="BuildEnabled").Constant,"Trial flag actually compiled into deployed RPF");
// Each injected block stores only PathfindParameters.MaxCost and uses the
// existing GoingToWork comparison. No native job fields or locals are added.
var removed=new HashSet<Instruction>();
foreach(var call in applies)
{
 Check(code[call.n+1].Operand is FieldReference store&&store.FullName.Contains("PathfindParameters::m_MaxCost"),"Budget result is written only to MaxCost");
 int first=call.n;
 for(int i=call.n-1;i>=0;i--)
 {
  if(code[i].OpCode.Code is Code.Ldloca or Code.Ldloca_S && code[i].Operand is VariableDefinition v&&v.VariableType.FullName=="Game.Pathfind.PathfindParameters")
  {first=i;if(i>0&&code[i-1].OpCode.Code is Code.Ldloca or Code.Ldloca_S&&code[i-1].Operand is VariableDefinition previous&&previous==v)first=i-1;break;}
 }
 Check(first<call.n&&code.Skip(first).Take(call.n+2-first).All(i=>i.OpCode.FlowControl!=FlowControl.Branch&&i.OpCode.FlowControl!=FlowControl.Cond_Branch),"Inserted allowance block has no route-flow branch");
 foreach(var i in code.Skip(first).Take(call.n+2-first))removed.Add(i);
}
string Body(MethodDefinition m,bool strip=false)
{
 if(!m.HasBody)return "";
 var instructions=m.Body.Instructions.Where(i=>!strip||!removed.Contains(i)).ToList();
 int Index(Instruction target){while(!instructions.Contains(target)&&target.Next!=null)target=target.Next;return instructions.IndexOf(target);}
 return string.Join("|",instructions.Select(i=>i.OpCode.Code+":"+(i.Operand switch {Instruction t=>"@"+Index(t),Instruction[] ts=>string.Join(",",ts.Select(t=>Index(t))),MemberReference member=>member.FullName,_=>i.Operand?.ToString()??""})))+" locals:"+string.Join(",",m.Body.Variables.Select(v=>v.VariableType.FullName));
}
foreach(var before in old.MainModule.Types.SelectMany(Types).Where(t=>t.Name!="<Module>"&&t.Namespace!="Unity.Entities.CodeGeneratedRegistry"))
{
 Check(allNew.TryGetValue(before.FullName,out var after),"Original type retained: "+before.FullName);
 Check(before.Fields.Select(f=>f.FullName).SequenceEqual(after.Fields.Select(f=>f.FullName)),"Original fields/job layout retained: "+before.FullName);
 foreach(var method in before.Methods)
 {
  if(before.FullName=="RealisticPathFinding.Mod"&&method.Name=="OnLoad")continue;
  var match=after.Methods.Single(m=>m.FullName==method.FullName);
  Check(Body(method)==Body(match,match==execute),"Only the two allowance blocks differ: "+method.FullName);
 }
}
Console.WriteLine($"PASS {checks} compiled RPF field/layout and strict instruction comparisons; only work-budget blocks and startup logging allowed.");
