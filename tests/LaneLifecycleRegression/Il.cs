using System.Reflection;
using System.Reflection.Emit;

record Instruction(OpCode Code, MemberInfo Member = null, int? Int32 = null);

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
