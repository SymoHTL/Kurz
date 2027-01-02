using System.Numerics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

/// <summary>
/// D25, T33: the values of an attribute, <c>[DataId("email", 3)]</c>, each a constant as a default value is (F12), and their read in generic code,
/// <c>f.Attribute&lt;DataIdAttribute&gt;()</c>, the attribute or <c>null</c>, known while the program compiles; and D26, what <c>DataId</c> of <c>std/</c> holds.
/// </summary>
public sealed partial class Checker
{
    /// <summary>A <c>data</c> value of constants (F12) as what an attribute, or a field of one, holds; no type of an expression has it as its constant.</summary>
    private sealed record MadeConstant(Expression Value) : Constant;

    /// <summary>D26: the largest number of a field, 29 bits, the most that Protocol Buffers has for one.</summary>
    private const int LargestDataId = 536_870_911;

    private const string DataIdName = "DataIdAttribute";

    /// <summary>What the build knows of a read of an attribute and of a chain of members on one, which is nullable and so has no constant of T6 as its own.</summary>
    private readonly Dictionary<Expression, Constant> knownReads = new(ReferenceEqualityComparer.Instance);

    private static readonly Dictionary<string, ConstantArgument> NothingBound = new(StringComparer.Ordinal);

    private Constant? KnownOf(Expression e) => knownReads.GetValueOrDefault(Unwrap(e));

    /// <summary>D25, F12: the value of an attribute, a construction of its type whose every argument is a constant, as a default that makes a <c>data</c> value is.</summary>
    private void CheckAttributeValue(AttributeMark a)
    {
        var reading = readingConstant;
        readingConstant = true; // as in CheckDefault
        var typed = CheckExpression(a.Value, new DataType(a.Type, []));
        readingConstant = reading;
        if (!typed.IsError && typed.Constant is null && !IsConstantData(a.Value))
        {
            Report(ErrorIds.DefaultNotConstant, a.Line, $"what `[{a.Name}(...)]` holds is constant, as a default value is: a literal, a value of an `enum`, a `data` value of constants, or literals that T6 folds (D25, F12)");
        }
    }

    /// <summary>T33, D25: <c>f.Attribute&lt;A&gt;()</c> of a pass's field, with one type and no value, as the read it becomes; null for any other expression.</summary>
    private static AttributeRead? AttributeAsked(Expression e, FieldPass pass) =>
        e is CallExpression { Callee: MemberAccess { Target: NameExpression n, Member: "Attribute", Conditional: false }, TypeArguments: [var asked], Arguments.Count: 0 } c && n.Name == pass.Variable
            ? new AttributeRead(c.Line, n.Name, pass.Field, $"the {pass.Kind} `{pass.Field.Name}`", asked)
            : null;

    /// <summary>
    /// T33, D25: the attribute before the field or the case that is of the type asked for or of one derived from it, as <c>f.Has&lt;A&gt;()</c> reads them, of the type
    /// <c>A?</c>; two of them are <c>type-mismatch</c>, as C#'s <c>GetCustomAttribute</c> throws for two.
    /// </summary>
    private Typed CheckAttributeRead(AttributeRead a)
    {
        var type = Resolve(a.Asked);
        if (Types.IsError(type) || AttributeOf(type, a.Line) is not { } wanted)
        {
            return Typed.Error;
        }

        var found = a.Field.Attributes.Where(x => x.Type.Chain.Contains(wanted)).ToList();
        if (found.Count > 1)
        {
            Report(ErrorIds.TypeMismatch, a.Line, $"{a.Of} has {string.Join(" and ", found.Select(x => $"`[{x.Name}]`"))}, each a `{type.Text}`, and `{a.Variable}.Attribute` gives one: name the type of one of them (T33, D25)");
            return Typed.Error;
        }

        var held = found.FirstOrDefault();
        model.RecordAttribute(a, held);
        knownReads[a] = held is null ? new NullConstant() : new MadeConstant(held.Value);
        return new Typed(Types.Nullable(type));
    }

    /// <summary>T34: <c>f.Attribute&lt;A&gt;()</c> of a loop over <c>T.Fields</c> on a function's text, a value of the type <c>A?</c>; null for any other call.</summary>
    private Typed? AttributeOfText(CallExpression c)
    {
        if (c is not { Callee: MemberAccess { Target: NameExpression target, Member: "Attribute", Conditional: false }, TypeArguments: [var asked], Arguments.Count: 0 }
            || Lookup(target.Name, capture: false).Variable is not { } variable || !(textFieldTypes.ContainsKey(variable) || textValueTypes.ContainsKey(variable)))
        {
            return null;
        }

        var type = Resolve(asked);
        return Types.IsError(type) || AttributeOf(type, c.Line) is null ? Typed.Error : new Typed(Types.Nullable(type));
    }

    /// <summary>T33, D25: what the build knows of a member read after <c>?.</c> from an attribute it knows: <c>null</c> where the chain stopped, or the constant the attribute holds.</summary>
    private void KnowMember(MemberAccess m)
    {
        if ((KnownOf(m.Target) switch { NullConstant none => none, MadeConstant made => HeldBy(made.Value, m.Member), _ => null }) is { } known)
        {
            knownReads[m] = known;
        }
    }

    /// <summary>
    /// The constant that a field of the primary constructor has in a <c>data</c> value of constants, from its argument or its default (D11), a number
    /// as the field's type holds it; null where the value is no such construction, or where the field has no constant. The checker of the file that
    /// writes the value read it: this one, that of a folder the file uses or that of <c>std/</c>, whose <c>Uuid</c> has numbers.
    /// </summary>
    private Constant? HeldBy(Expression value, string field)
    {
        if (Unwrap(value) is not CallExpression c)
        {
            return null;
        }

        var read = used.Values.Append(std).Select(u => u?.model).FirstOrDefault(m => m?.TryCallOf(c) is not null) ?? model;
        if (read.TryCallOf(c) is not { Kind: CallKind.DataNew, Result: DataType { Symbol: var symbol } } info
            || symbol.ConstructorFields.FindIndex(f => f.Name == field) is var slot && slot < 0)
        {
            return null;
        }

        var type = symbol.ConstructorFields[slot].Type;
        var at = info.Binding.ToList().IndexOf(slot);
        var constant = at < 0
            ? symbol.DefaultOf(slot).Value is { } written ? Folded(written, type, NothingBound, c.Line)?.Value : null
            : read.TryTypeOf(c.Arguments[at].Value)?.Constant ?? (IsConstantData(c.Arguments[at].Value, read) ? new MadeConstant(c.Arguments[at].Value) : null);
        return constant is null or NullConstant or MadeConstant ? constant : AsField(constant, Types.NonNull(type) ?? type);
    }

    /// <summary> D26: a field's <c>[DataId]</c> gives a name, a number from 1 to <see cref="LargestDataId"/> or both, and no two fields of a type, those
    /// of its base among them (D7), the same name or the same number (section 4); the same of the cases of a named union; <c>data-id</c>, at the second of
    /// the two. The type <paramref name="of"/> has the <paramref name="members"/>, each a <paramref name="kind"/> by its name with its attributes.
    /// </summary>
    private void CheckDataIds(string of, string kind, TypeDeclaration declaration, IEnumerable<(string Name, List<AttributeMark> Attributes)> members)
    {
        if (!dataTypes.TryGetValue(DataIdName, out var root))
        {
            return;
        }

        var taken = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            foreach (var a in member.Attributes.Where(x => x.Type.Chain.Contains(root)))
            {
                var own = ReferenceEquals(a.Declaring, declaration); // a base's are said at the base
                var (name, number) = (HeldBy(a.Value, "Name"), HeldBy(a.Value, "Number"));
                if (own && name is NullConstant && number is NullConstant)
                {
                    Report(ErrorIds.DataId, a.Line, $"`[{a.Name}]` before `{member.Name}` says nothing: it gives the {kind} a name, a number or both, `[{a.Name}(\"{member.Name}\", 1)]` (D26)");
                }

                if (own && number is IntegerConstant n && (n.Value < BigInteger.One || n.Value > LargestDataId))
                {
                    Report(ErrorIds.DataId, a.Line, $"the number {n.Value} of `{member.Name}` is none of a {kind}'s, which are 1 to {LargestDataId} (D26)");
                }

                foreach (var (key, what) in new[] { (name is StringConstant s ? "\"" + s.Value : null, "name"), (number is IntegerConstant i ? i.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null, "number") })
                {
                    if (key is not null && !taken.TryAdd(key, member.Name) && own && taken[key] != member.Name)
                    {
                        Report(ErrorIds.DataId, a.Line, $"`{member.Name}` has the {what} {(what == "name" ? key + "\"" : key)} that `{taken[key]}` of `{of}` has (D26)");
                    }
                }
            }
        }
    }
}
