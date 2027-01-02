using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using NullType = Kurz.Compiler.Semantics.NullType;
using UnionType = Kurz.Compiler.Semantics.UnionType;

namespace Kurz.Compiler.Emit;

/// <summary> D16, N5: a <c>mut</c> method that runs on a value of a nullable place, <c>w.One?.Gone(w)</c>, while code it runs sets that place to
/// <c>null</c>. The method keeps the value it was called on to its end, and what it writes from then on is lost. The call writes down the
/// nullable places its place lies in, one record for each in the list its heap keeps of the open handles (<c>std.PlaceKept</c>), and an
/// assignment that can put <c>null</c> into a place of such a type asks that list: where a call works in the place, the assignment writes the
/// tag alone, so that the value stays in the room of the <c>null</c>, where the method goes on in it, and the last of the calls lets go of it at
/// the end of its statement. A new value assigned after that takes the room, and the method goes on in it, as D16 says for a place that holds a
/// value all along. A program without such a call, or without such an assignment for a place of its type, is emitted once and has neither (<see
/// cref="Emit"/>).
/// </summary>
public sealed partial class Emitter
{
    /// <summary>The 32-bit number at byte 8 of a record in the list of a heap's handles, where a handle has its descriptor: that the record is a place's (<c>std.PlaceKept</c>).</summary>
    private const string PlaceRecord = "-2";

    /// <summary>The nullable types whose places the calls write down, by their names, as the emission before this one found them; none in the first.</summary>
    private readonly IReadOnlySet<string> stepped;

    /// <summary>The nullable types a place of a call lies in, where the code the call runs can reach the place, as this emission finds them.</summary>
    private readonly HashSet<string> steps = new(StringComparer.Ordinal);

    /// <summary>The nullable types of the places that an assignment to a place other code reaches can set to <c>null</c>, as this emission finds them.</summary>
    private readonly HashSet<string> nulled = new(StringComparer.Ordinal);

    private int stepNames;

    /// <summary>The nullable types whose places the calls of the program write down: those a call works in, where an assignment can set a place of one of them to <c>null</c>.</summary>
    private HashSet<string> Stepped() => steps.Overlaps(nulled) ? steps : [];

    /// <summary>
    /// The place of a value read as <paramref name="type"/> (<see cref="NarrowedPlace(string, KurzType, KurzType, int)"/>), at the end of <paramref name="path"/>, for a call, among whose
    /// <paramref name="within"/> the nullable place it lies in counts where other code can reach it.
    /// </summary>
    private string SteppedPlace(PlaceBlocks? within, Expression path, string place, KurzType stored, KurzType type, int line)
    {
        var (narrowed, held) = NarrowedPlace(place, stored, type, line);
        if (within is not null && !ReferenceEquals(held, stored) && ReachedByOthers(path))
        {
            LiesIn(within, place, stored);
        }

        return narrowed;
    }

    /// <summary>The nullable place <paramref name="place"/>, in which the place of a call lies with no block between them, put into <paramref name="within"/> where the code the call runs leads to an instance.</summary>
    private void LiesIn(PlaceBlocks within, string place, KurzType stored)
    {
        if (!within.Leads || stored is not UnionType union || Types.NonNull(union) is not DataType)
        {
            return;
        }

        steps.Add(Lower.Mangle(union));
        if (stepped.Contains(Lower.Mangle(union)))
        {
            within.Steps.Add((place, union));
        }
    }

    /// <summary>
    /// The records of the nullable places a call works in, made once the call has its last place, each taken off the list at every way out
    /// of the statement, where the last call that works in a place set to <c>null</c> lets go of the value it left there.
    /// </summary>
    private void HoldSteps(PlaceBlocks within)
    {
        foreach (var (place, type) in within.Steps)
        {
            var record = fn.Value($"call ptr {RuntimeFunction("Allocate")}(i64 {HandleSize})");
            fn.Emit($"store ptr {place}, ptr {record}");
            fn.Emit($"store i32 {PlaceRecord}, ptr {HandleField(record, 8)}");
            fn.Emit($"store i32 0, ptr {HandleField(record, StateAt)}"); // no value left there
            fn.Emit($"store i32 1, ptr {HandleField(record, InFlightAt)}"); // no descriptor for a walk of the list to close
            fn.Emit($"call void {RuntimeFunction("HandleListed")}(ptr {record})");
            var name = $"step#{++stepNames}";
            standIns[(fn, name)] = () =>
            {
                fn.Emit($"call void {StepEnded(type)}(ptr {record})");
                return null;
            };
            regions[^1].Add((name, type));
        }
    }

    private string StepEnded(UnionType type) => Helper($"step.ended.{Lower.Mangle(type)}", "void", ["ptr"], () =>
    {
        var place = fn.Value($"call ptr {StdFunction("PlaceLeft")}(ptr %a0)");
        var left = fn.Label("left");
        var done = fn.Label("done");
        fn.CondBranch(fn.Value($"icmp eq ptr {place}, null"), done, left);
        fn.Block(left);
        var inner = Types.NonNull(type)!;
        if (Counted(inner))
        {
            Release(fn.Value($"load {Ir(inner)}, ptr {RoomOf(type, place)}"), inner);
        }

        fn.Branch(done);
        fn.Block(done);
        fn.Return(null);
    });

    private string RoomOf(UnionType type, string place) => fn.Value($"getelementptr {Ir(type)}, ptr {place}, i32 0, i32 1");

    /// <summary>
    /// The nullable types whose place an assignment of a value of the type <paramref name="given"/> to a place of <paramref name="type"/>
    /// can set to <c>null</c>, written down: of <c>null</c> itself the place's own, and of another value each that stands in it with no block between them.
    /// </summary>
    private void CanSetNull(KurzType type, KurzType given)
    {
        foreach (var name in Nullables(given is NullType ? type : given))
        {
            nulled.Add(name);
        }
    }

    /// <summary>Whether a value of the type has a nullable place in it, with no block between them, that a call writes down.</summary>
    private bool HoldsStep(KurzType type) => stepped.Count > 0 && Nullables(type).Any(stepped.Contains);

    private IEnumerable<string> Nullables(KurzType type) => type switch
    {
        DataType data when !layout.IsBlock(data) => Layout.Fields(data).SelectMany(Nullables),
        UnionType union => (Types.NonNull(union) is DataType ? [Lower.Mangle(union)] : Enumerable.Empty<string>()).Concat(union.Cases.SelectMany(Nullables)),
        _ => [],
    };

    /// <summary>
    /// An assignment to a place that calls can work in (<see cref="Store"/>): the plain one where the heap keeps no record, and else part by part, so that each
    /// nullable place a call works in keeps its value under a <c>null</c>.
    /// </summary>
    private void StoreStepped(string value, KurzType type, string place)
    {
        var helper = Helper($"store.{Lower.Mangle(type)}", "void", ["ptr", Ir(type)], () =>
        {
            var kept = fn.Label("kept");
            var plain = fn.Label("plain");
            fn.CondBranch(fn.Value($"call i1 {StdFunction("PlacesHeld")}()"), kept, plain);
            fn.Block(kept);
            fn.Emit($"call void {StoreKept(type)}(ptr %a0, {Ir(type)} %a1)");
            fn.Return(null);
            fn.Block(plain);
            StorePlain("%a1", type, "%a0");
            fn.Return(null);
        });
        fn.Emit($"call void {helper}(ptr {place}, {Ir(type)} {value})");
    }

    private void StorePart(string value, KurzType type, string place)
    {
        if (HoldsStep(type))
        {
            fn.Emit($"call void {StoreKept(type)}(ptr {place}, {Ir(type)} {value})");
        }
        else
        {
            StorePlain(value, type, place);
        }
    }

    private string StoreKept(KurzType type) => Helper($"store.kept.{Lower.Mangle(type)}", "void", ["ptr", Ir(type)], () =>
    {
        if (type is DataType data)
        {
            var fields = Layout.Fields(data);
            for (var i = 0; i < fields.Count; i++)
            {
                StorePart(fn.Value($"extractvalue {Ir(data)} %a1, {Number(i)}"), fields[i], fn.Value($"getelementptr {Ir(data)}, ptr %a0, i32 0, i32 {Number(i)}"));
            }

            fn.Return(null);
            return;
        }

        var plain = fn.Label("plain");
        if (type is UnionType union && Types.NonNull(union) is DataType inner)
        {
            var tag = Tag("%a1", union);
            var was = fn.Value($"xor i1 {IsCase(Tag(fn.Value($"load {Ir(union)}, ptr %a0"), union), union, Types.Null)}, true");
            var becomes = fn.Value($"xor i1 {IsCase(tag, union, Types.Null)}, true");
            var into = fn.Label("into");
            if (stepped.Contains(Lower.Mangle(union)))
            {
                var kept = fn.Label("kept");
                var tagged = fn.Label("tagged");
                var done = fn.Label("done");
                fn.CondBranch(fn.Value($"call i1 {StdFunction("PlaceKept")}(ptr %a0, i1 {was}, i1 {becomes})"), kept, plain);
                fn.Block(kept);
                fn.Emit($"store i{Number(layout.TagBits(union))} {tag}, ptr %a0"); // the value in the room stays, for the calls that work in it
                fn.Branch(tagged);
                fn.Block(tagged);
                fn.CondBranch(becomes, into, done);
                fn.Block(done);
                fn.Return(null);
            }
            else
            {
                fn.CondBranch(fn.Value($"and i1 {was}, {becomes}"), into, plain);
            }

            fn.Block(into);
            StorePart(Payload("%a1", union, inner), inner, RoomOf(union, "%a0"));
            fn.Return(null);
            fn.Block(plain);
        }

        StorePlain("%a1", type, "%a0");
        fn.Return(null);
    });
}
