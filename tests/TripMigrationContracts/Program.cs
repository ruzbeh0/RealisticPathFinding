using System.Reflection;
using System.Reflection.Emit;

if (args.Length != 2)
    throw new ArgumentException("Supply the installed Managed folder and the freshly built RealisticPathFinding.dll.");
string managed = Path.GetFullPath(args[0]);
AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
{
    string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
};
Assembly game = Assembly.LoadFrom(Path.Combine(managed, "Game.dll"));
Assembly mod = Assembly.LoadFrom(Path.GetFullPath(args[1]));
Type system = mod.GetType("RealisticPathFinding.Systems.RPFTripNeededSystem", true);
Type job = system.GetNestedType("CitizenJob", BindingFlags.NonPublic);
const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

Type cooldown = game.GetType("Game.Citizens.LeisureSeekerCooldown", true);
Check(cooldown.GetField("m_EndFrame")?.FieldType == typeof(uint) && cooldown.GetField("m_SimulationFrame") == null,
    "Installed cooldown uses an absolute uint expiry, with no old timestamp field.");
Check(job != null, "Compiled replacement contains its citizen trip job.");
foreach ((string field, string component) in new[]
{
    ("m_CurrentVisits", "Game.Citizens.CurrentVisit"),
    ("m_RideBuildings", "Game.Buildings.AmusementRideBuilding"),
    ("m_CurrentOverlayDistrictData", "Game.Areas.CurrentOverlayDistrict"),
    ("m_LeisureDistricts", "Game.Areas.LeisureDistrict")
})
    Check(job.GetField(field, all)?.FieldType.GetGenericArguments().Any(t => t.FullName == component) == true,
        $"Trip job carries the native {component} lookup.");

List<Instruction> execute = Il.Read(job.GetMethods(all).Single(m => m.Name == "Execute"));
List<Instruction> update = Il.Read(system.GetMethod("OnUpdate", all));
List<Instruction> create = Il.Read(system.GetMethod("OnCreate", all));
List<Instruction> pets = Il.Read(job.GetMethod("ArePetsAllowed", all));
int expiryStore = execute.FindIndex(i => i.Code == OpCodes.Stfld && i.Member is FieldInfo f &&
    f.DeclaringType == cooldown && f.Name == "m_EndFrame");
Check(expiryStore >= 0 && execute.Count(i => i.Code == OpCodes.Stfld && i.Member is FieldInfo f && f.DeclaringType == cooldown) == 1,
    "Failed leisure paths store one cooldown expiry.");
FieldInfo duration = game.GetType("Game.Simulation.CitizenBehaviorSystem", true)
    .GetField("kLeisureSeekerCooldownFrames", all);
var expiryInputs = execute.Skip(Math.Max(0, expiryStore - 10)).Take(10).ToArray();
Check(expiryInputs.Any(i => i.Member is FieldInfo f && f.Name == "m_SimulationFrame") &&
    expiryInputs.Any(i => i.Member == duration) && expiryInputs.Any(i => i.Code == OpCodes.Add),
    "The writer adds exactly the native cooldown duration to the current simulation frame.");
Check(execute.Count(i => i.Member is MethodInfo m && m.Name == "GetPriority" && m.DeclaringType?.Name == "TripPriorityParametersData") == 2,
    "Known and searched destinations retain purpose-based priority.");
Check(execute.Count(i => i.Member is MethodInfo m && m.Name == "GetMaxCost" && m.DeclaringType?.Name == "TripPriorityParametersData") == 2,
    "Both destination paths retain priority-derived maximum path costs.");
Check(execute.Count(i => i.Code == OpCodes.Ldfld && i.Member is FieldInfo f && f.Name == "m_WalkSpeed" && f.DeclaringType?.Name == "HumanData") == 2,
    "Both search paths use the human prefab's walking speed.");
Check(execute.Count(i => i.Code == OpCodes.Stfld && i.Member is FieldInfo f && f.Name == "m_VehicleTypes" && f.DeclaringType?.Name == "PathfindParameters") == 2,
    "Both personal-car search paths write explicit vehicle-class restrictions.");
Check(create.Any(i => i.Member is MethodInfo m && m.Name == "Exclude" && m.IsGenericMethod &&
    m.GetGenericArguments().Any(t => t.FullName == "Game.Citizens.EngagedInActivity")),
    "Citizens engaged in a native activity are excluded from trip spawning.");
Check(execute.Count(i => i.Code == OpCodes.Stfld && i.Member is FieldInfo f && f.DeclaringType?.Name == "VisitorLeftEvent" && f.Name == "m_Citizen") >= 3,
    "Teleport, fallback and normal departure paths construct native visitor departure events.");
Check(update.Any(i => i.Member is MethodInfo m && m.Name == "GetEventWriter" && m.DeclaringType?.Name == "LocationVisitorSystem") &&
    update.Any(i => i.Member is MethodInfo m && m.Name == "AddJobHandleForProducer" && m.DeclaringType?.Name == "LocationVisitorSystem"),
    "Native visitor events include writer dependencies and producer registration.");
Check(execute.Any(i => i.Code == OpCodes.Stfld && i.Member is FieldInfo f && f.Name == "m_PenaltyCounter") &&
    execute.Any(i => i.Integer == byte.MaxValue),
    "Failed home/move-away direct recovery preserves the native citizen penalty.");
Check(pets.Any(i => i.Member is MethodInfo m && m.Name == "GetOverlayDistrict") &&
    pets.Any(i => i.Member is FieldInfo f && f.Name == "m_RideBuildings"),
    "Pet trip eligibility honors leisure districts and ride venues.");
Type petJob = system.GetNestedType("PetTargetJob", BindingFlags.NonPublic);
bool WritesCurrentBuilding(Instruction i, string name) => i.Member is MethodInfo m && m.Name == name && m.IsGenericMethod &&
    m.GetGenericArguments().Any(t => t.FullName == "Game.Citizens.CurrentBuilding");
List<Instruction> petTargets = Il.Read(petJob.GetMethods(all).Single(m => m.Name == "Execute"));
Check(petTargets.Any(i => WritesCurrentBuilding(i, "AddComponent")) && !petTargets.Any(i => WritesCurrentBuilding(i, "SetComponent")),
    "A pet teleport survives CurrentBuilding having been removed earlier in the same command buffer.");
Check(update.Any(i => i.Member is MethodInfo m && m.Name == "IsGameLoading" && m.DeclaringType?.Name == "SimulationGuard"),
    "RPF's existing load guard is retained.");
Type buyer = mod.GetType("RealisticPathFinding.Systems.RPFResourceBuyerSystem", true).GetNestedType("HandleBuyersJob", BindingFlags.NonPublic);
Type classes = game.GetType("Game.Vehicles.CarTypes", true);
foreach ((string search, string vehicleClass) in new[]
{
    ("FindShopForCitizen", "PersonalCar"), ("FindShopForCompany", "DeliveryTruck")
})
{
    int mask = Convert.ToInt32(classes.GetField(vehicleClass).GetRawConstantValue());
    var instructions = Il.Read(buyer.GetMethod(search, all));
    bool found = instructions.Select((instruction, index) => (instruction, index)).Any(item =>
        item.instruction.Code == OpCodes.Stfld && item.instruction.Member is FieldInfo f &&
        f.Name == "m_VehicleTypes" && f.DeclaringType?.FullName == "Game.Pathfind.PathfindParameters" &&
        item.index > 0 && instructions[item.index - 1].Integer == mask);
    Check(found, $"{search} supplies the actual {vehicleClass} class mask to destination search.");
}

Type executor = game.GetType("Game.Pathfind.PathfindJobs", true).GetNestedType("PathfindExecutor", BindingFlags.NonPublic);
MethodInfo reject = executor.GetMethod("DisallowConnection", all);
var rejectionCode = Il.Read(reject);
Check(rejectionCode.Any(i => i.Member is FieldInfo f && f.Name == "m_RestrictedVehicles") &&
    rejectionCode.Any(i => i.Member is FieldInfo f && f.Name == "m_VehicleTypes") &&
    rejectionCode.Any(i => i.Code == OpCodes.And),
    "The installed pathfinder intersects lane restrictions with the supplied request vehicle mask.");
// Exercise only ordinary road connections with no access/parking flags. These
// branches use value fields only and do not access native containers or ECS.
foreach (string vehicleClass in new[] { "PersonalCar", "DeliveryTruck" })
{
    object instance = Activator.CreateInstance(executor);
    FieldInfo requestField = executor.GetField("m_Parameters", all);
    object request = Activator.CreateInstance(requestField.FieldType);
    object mask = Enum.ToObject(classes, classes.GetField(vehicleClass).GetRawConstantValue());
    Type methods = game.GetType("Game.Pathfind.PathMethod", true);
    object road = Enum.ToObject(methods, methods.GetField("Road").GetRawConstantValue());
    requestField.FieldType.GetField("m_Methods").SetValue(request, road);
    requestField.FieldType.GetField("m_VehicleTypes").SetValue(request, mask);
    requestField.SetValue(instance, request);
    ParameterInfo[] parameters = reject.GetParameters();
    object[] inputs = parameters.Select(p => Activator.CreateInstance(p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType)).ToArray();
    inputs[2].GetType().GetField("m_RestrictedVehicles").SetValue(inputs[2], mask);
    inputs[2].GetType().GetField("m_Methods").SetValue(inputs[2], road);
    Check((bool)reject.Invoke(instance, inputs), $"Installed pathfinder rejects an explicitly restricted {vehicleClass} request before any native-container access.");
    requestField.FieldType.GetField("m_VehicleTypes").SetValue(request, Enum.ToObject(classes, 0));
    requestField.SetValue(instance, request);
    Check(!(bool)reject.Invoke(instance, inputs), $"An omitted request class fails to enforce the {vehicleClass} road restriction, demonstrating why the buyer mask is required.");
    string otherClass = vehicleClass == "PersonalCar" ? "DeliveryTruck" : "PersonalCar";
    requestField.FieldType.GetField("m_VehicleTypes").SetValue(request,
        Enum.ToObject(classes, classes.GetField(otherClass).GetRawConstantValue()));
    requestField.SetValue(instance, request);
    Check(!(bool)reject.Invoke(instance, inputs), $"A {vehicleClass}-only restriction does not incorrectly block the other vehicle class.");
}
Console.WriteLine($"PASS: {checks} compiled trip/buyer migration checks, including pure installed vehicle-restriction branches. No Unity world, jobs or simulation executed.");

record Instruction(OpCode Code, MemberInfo Member = null, int? Integer = null);

static class Il
{
    static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null))
        .ToDictionary(c => unchecked((ushort)c.Value));

    public static List<Instruction> Read(MethodBase method)
    {
        byte[] bytes = method.GetMethodBody().GetILAsByteArray();
        var result = new List<Instruction>();
        for (int p = 0; p < bytes.Length;)
        {
            ushort value = bytes[p++];
            if (value == 0xfe) value = (ushort)(0xfe00 | bytes[p++]);
            OpCode code = Codes[value];
            MemberInfo member = null;
            int? integer = null;
            switch (code.OperandType)
            {
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    member = method.Module.ResolveMember(BitConverter.ToInt32(bytes, p), method.DeclaringType.GetGenericArguments(),
                        method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes);
                    p += 4;
                    break;
                case OperandType.InlineI: integer = BitConverter.ToInt32(bytes, p); p += 4; break;
                case OperandType.ShortInlineI: integer = (sbyte)bytes[p++]; break;
                case OperandType.InlineBrTarget:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.ShortInlineR: p += 4; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: p += 8; break;
                case OperandType.InlineVar: p += 2; break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineVar: p++; break;
                case OperandType.InlineSwitch: p += 4 + BitConverter.ToInt32(bytes, p) * 4; break;
            }
            if (code == OpCodes.Ldc_I4_M1) integer = -1;
            else if (code.Value >= OpCodes.Ldc_I4_0.Value && code.Value <= OpCodes.Ldc_I4_8.Value)
                integer = code.Value - OpCodes.Ldc_I4_0.Value;
            result.Add(new Instruction(code, member, integer));
        }
        return result;
    }
}
