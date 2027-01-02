using System.Globalization;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Emit;

public sealed partial class Emitter
{
    // ---- the tests (chapter 20) --------------------------------------------------------------------

    /// <summary>
    /// Y2, Y5: the top-level code of the build of <c>kurz test</c>, which runs no statement of the program's (D1): the table of its tests,
    /// in the order of the file, each entry the test's function, its name as written and its line, and the runtime's <c>RunTests</c>,
    /// which runs each in an actor of its own and ends the process with the exit code of the run. A test's function is queued as a
    /// function the code calls is, with its own line as the statement that queued it, and named by that line, since its name, a string
    /// literal, holds what no IR name may (<see cref="Instance"/>); a trace names it <c>test "name"</c>. The runner takes the run's seed
    /// (<see cref="RunSeed"/>: <c>KURZ_SEED</c>, else the build's), its bits as an <c>i64</c>, and starts its generators with it before the first test, and whether the build is ordered (Y11).
    /// Y12: each entry holds the hash of the test's name too, from which and the run's seed (<see cref="RunSeed"/>) the runtime makes the
    /// test's as <see cref="TestRunner.SeedOf"/> says, and the runner takes <c>KURZ_TEST</c>, read at the start as <c>KURZ_THREADS</c> is, which names the one test a process of
    /// <c>kurz test</c> runs; the tests, with their bounds of time (Y16), the values of their names, their tags and their skips (Y18), are
    /// what <see cref="EmittedProgram.Tests"/> gives the command, which alone reads a skip: the program run without the variable runs a
    /// skipped test too. Y17: a test with rows has an entry for each row in place of its own, the row's function, its name and the row as
    /// written, the test's line and the test's seed; each entry ends with the test's index among the tests and the row's among the test's
    /// rows, -1 for a test without parameters, by which <c>KURZ_TEST</c> names it, <c>3</c> or <c>3.2</c>; the generated inputs of a test with
    /// parameters are the entry after its rows' (<see cref="Inputs"/>), and where no input is made for the type of one, the table has no such entry
    /// and <see cref="EmittedProgram.Tests"/> has one that starts nothing (<see cref="TestEntry.Ungenerated"/>).
    /// </summary>
    private void EmitTestRun()
    {
        const string Entry = "{ ptr, %kz.str, i64, i64, %kz.str, i64, i64 }";
        var entries = new List<string>();
        foreach (var (test, t) in Model.Tests.Index())
        {
            var own = unchecked((long)TestRunner.SeedOf(0, t.Name ?? string.Empty));
            var (file, line) = Placed(t.Line);
            var bound = t.Bound is { } b ? (long)((IntegerConstant)Model.TypeOf(b).Constant!).Value : TestRunner.DefaultBound;
            foreach (var (at, f) in Model.RunsOf(t).Index())
            {
                var row = at < (t.Rows?.Count ?? 0) ? t.Rows![at] : null;
                var inputs = row is null && Model.HasInputs(t);
                var part = row is null && !inputs ? string.Empty : "." + at.ToString(CultureInfo.InvariantCulture);
                var index = test.ToString(CultureInfo.InvariantCulture) + part;
                var key = $"{unit.Prefix}.test.{t.Line.ToString(CultureInfo.InvariantCulture)}{part}";
                var name = $"@\"{key}\"";
                if (inputs)
                {
                    name = Inputs(t, f, key, own);
                }
                else
                {
                    instances[key] = name;
                    pending.Enqueue((f, NoMap, name, features, row?.Line ?? t.Line));
                }

                var written = (t.Written ?? string.Empty) + (row is null ? string.Empty : " " + row.Written);
                entries.Add($"{Entry} {{ ptr {name}, %kz.str {StringValue(written)}, i64 {Number(line)}, i64 {Number(own)}, %kz.str {StringValue(file)}, i64 {Number(test)}, i64 {Number(part.Length == 0 ? -1 : at)} }}");
                testEntries.Add(new TestEntry(written, line, bound, t.Name ?? string.Empty, t.Tags ?? [], t.Skip) { File = file == unit.File ? null : file, Index = index, Row = row?.Written, Inputs = inputs });
            }

            if (Model.Ungenerated(t) is { } type)
            {
                testEntries.Add(new TestEntry(t.Written ?? string.Empty, line, bound, t.Name ?? string.Empty, t.Tags ?? [], t.Skip)
                {
                    File = file == unit.File ? null : file,
                    Index = string.Create(CultureInfo.InvariantCulture, $"{test}.{t.Rows!.Count}"),
                    Inputs = true,
                    Ungenerated = type.Text,
                });
            }
        }

        module.Global($"@kz.tests = internal constant [{Number(entries.Count)} x {Entry}] [{string.Join(", ", entries)}]");
        if (snapshots.Count > 0)
        {
            var (asked, where) = EmitVariable(TestRunner.SnapshotsVariable, "snapshots");
            fn.Emit($"call void {RuntimeFunction("SnapshotsStart")}(i32 {asked}, %kz.str {where})");
        }

        EmitExploration();
        var (found, named) = EmitVariable(TestRunner.Variable, "test");
        if (Model.Tests.Any(Model.HasInputs))
        {
            EmitInputs(entries.Count, found, named);
        }

        fn.Emit($"call void {RuntimeFunction("RunTests")}(ptr @kz.tests, i64 {Number(entries.Count)}, i64 {RunSeed()}, i1 {(ordered ? "true" : "false")}, i32 {found}, %kz.str {named}, ptr {(snapshots.Count > 0 ? KeepSnapshots() : "null")})");
    }

    /// <summary>
    /// Y22: where <c>KURZ_SCHEDULE</c> is set, the order of the actors is the one it holds (the runtime's <c>Explored</c>), and each choice of
    /// the run goes to the file <c>KURZ_CHOICES</c> names, opened once, before the first of them.
    /// </summary>
    private void EmitExploration()
    {
        const string File = "@kz.choices";
        module.Global($"{File} = internal global i32 -1");
        var keep = Helper("choices.keep", "void", ["ptr", "i64"], () =>
        {
            ValuesFailBelow(SysCall("WriteFile", $"i32 {fn.Value($"load i32, ptr {File}")}, ptr %a0, i64 %a1"), "%a1", "ChoicesFailed");
            fn.Return(null);
        });
        var (asked, order) = EmitVariable(TestRunner.ScheduleVariable, "schedule");
        var opens = fn.Label("choices.open");
        var done = fn.Label("choices.done");
        fn.CondBranch(fn.Value($"call i1 {RuntimeFunction("Explored")}(i32 {asked}, %kz.str {order}, ptr {keep})"), opens, done);
        fn.Block(opens);
        var (_, path) = EmitVariable(TestRunner.ChoicesVariable, "choices");
        var copy = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {path})");
        var opened = SysCall("OpenFile", $"ptr {copy}, i1 true");
        FreePath(copy, path);
        ValuesFailBelow(opened, "0", "ChoicesFailed");
        fn.Emit($"store i32 {fn.Value($"trunc i64 {opened} to i32")}, ptr {File}");
        fn.Branch(done);
        fn.Block(done);
    }

    /// <summary>
    /// Y22: after a <c>send</c> or a <c>spawn</c>, in the build of <c>kurz test</c> alone, the place where a run that explores an order can let
    /// another actor go first (the runtime's <c>Preempted</c>).
    /// </summary>
    private void EmitPreemption()
    {
        if (runsTests)
        {
            fn.Emit($"call void {RuntimeFunction("Preempted")}()");
        }
    }

    /// <summary>Y22: the seed of the run: what <c>KURZ_SEED</c> holds, which the runner sets for each process, else the build's.</summary>
    private string RunSeed()
    {
        var (found, text) = EmitVariable(TestRunner.SeedVariable, "seed");
        return fn.Value($"call i64 {RuntimeFunction("SeedRead")}(i32 {found}, %kz.str {text}, i64 {Number(unchecked((long)seed))})");
    }

    /// <summary>
    /// Y6: <c>check condition</c>, which goes on where the condition holds and otherwise calls the runtime's <c>CheckFailed</c> with the
    /// condition's text, the crash of the actor that runs it, at the file and the line of the <c>check</c>. For a comparison whose two sides
    /// show their values (<see cref="Assertion"/>), each side is evaluated once, compared as the comparison compares them, and on the path
    /// of the failure shown after the text, <c>names.Count == 2 (3 == 2)</c>, each as a hole of an interpolation shows it (L6, F1). A side
    /// read through a <c>mut</c> parameter, the place of its caller's, takes no count of its own where nothing after it in the statement
    /// calls (<c>compiler/README.md</c>), and the text of the other side can run a <c>Text()</c> of the program that assigns that place; so
    /// the path of the failure takes a count of each counted side before it makes a text, and lets go of them once the text is joined, as
    /// the line <c>check-operands-fenced</c> of <c>ListTests</c> holds. A contract's clause (I2) calls <paramref name="runtime"/>,
    /// <c>ContractFailed</c>, with <paramref name="prefix"/> before the text.
    /// </summary>
    private void EmitAssertion(AssertionStatement a, string runtime = "CheckFailed", string prefix = "")
    {
        var assertion = Model.AssertionOf(a);
        var failed = fn.Label("checkfailed");
        var passed = fn.Label("checked");
        if (assertion.Comparison is not { } b)
        {
            fn.CondBranch(EmitExpression(a.Condition), passed, failed);
            fn.Block(failed);
            Failed(StringValue(prefix + assertion.Text));
            fn.Block(passed);
            return;
        }

        var leftType = TypeOf(b.Left);
        var rightType = TypeOf(b.Right);
        var left = EmitExpression(b.Left);
        var right = EmitExpression(b.Right);
        fn.CondBranch(Compared(b, left, leftType, right, rightType), passed, failed);
        fn.Block(failed);
        var sides = new[] { (left, leftType), (right, rightType) }.Where(side => Counted(side.Item2) && side.Item1 != "null").ToList();
        foreach (var (value, type) in sides)
        {
            Retain(value, type);
        }

        var text = Joined([LiteralPiece(prefix + assertion.Text + " ("), PieceOf(left, leftType, b.Left.Line), LiteralPiece($" {Spelled(b.Operator)} "), PieceOf(right, rightType, b.Right.Line), LiteralPiece(")")]);
        foreach (var (value, type) in sides)
        {
            Release(value, type);
        }

        Failed(text);
        fn.Block(passed);

        void Failed(string words)
        {
            fn.Emit($"call void {RuntimeFunction(runtime)}(%kz.str {words}, {Site(a.Line)})");
            fn.Unreachable();
        }
    }

    /// <summary>
    /// Y20: <c>check snapshot(value)</c>: the value's text, made as <c>print</c> makes it (A4), handed to the runtime's <c>Snapshot</c> with
    /// the number of the form among the program's, its stored text, the literal beside it or what the build read of its
    /// file (<see cref="SnapshotEntry"/>), and the value as written, which the words of a failure show.
    /// </summary>
    private void EmitSnapshot(SnapshotStatement s)
    {
        var entry = snapshots[s.Start];
        var type = TypeOf(s.Value);
        var text = Text(EmitExpression(s.Value), type, s.Value.Line);
        fn.Emit($"call void {RuntimeFunction("Snapshot")}(i64 {Number(entry.Number)}, i1 {(entry.Stored is null ? "false" : "true")}, %kz.str {StringValue(entry.Stored ?? string.Empty)}, %kz.str {text}, %kz.str {StringValue(s.Text)}, {Site(s.Line)})");
    }

    /// <summary>
    /// Y20: the function that writes the texts the process of one test kept to the file <c>KURZ_SNAPSHOTS</c> names after its first eight
    /// letters, <c>compare:</c> or <c>accept::</c>, which the runner made: nothing where it kept none or the variable names none. A failure
    /// of the write ends the process as one of the values for the run does, so that the runner takes no part of the texts for the whole.
    /// </summary>
    private string KeepSnapshots() => Helper("snapshots.keep", "void", [], () =>
    {
        var count = fn.Value($"call i64 {RuntimeFunction("SnapshotCount")}()");
        var writes = fn.Label("snapshots.write");
        var done = fn.Label("snapshots.done");
        fn.CondBranch(fn.Value($"icmp sgt i64 {count}, 0"), writes, done);
        fn.Block(writes);
        var (_, value) = EmitVariable(TestRunner.SnapshotsVariable, "snapshots");
        var copy = fn.Value($"call ptr {RuntimeFunction("CPath")}(%kz.str {value})");
        var opened = SysCall("OpenFile", $"ptr {fn.Value($"getelementptr i8, ptr {copy}, i64 {Number(TestRunner.SnapshotsPrefix)}")}, i1 true");
        FreePath(copy, value);
        ValuesFailBelow(opened, "0", "SnapshotsFailed");
        var file = fn.Value($"trunc i64 {opened} to i32");
        ValuesFailBelow(SysCall("WriteFile", $"i32 {file}, ptr {fn.Value($"call ptr {RuntimeFunction("ValueBytes")}()")}, i64 {count}"), count, "SnapshotsFailed");
        ValuesFailBelow(SysCall("CloseFile", $"i32 {file}"), "0", "SnapshotsFailed");
        fn.Branch(done);
        fn.Block(done);
        fn.Return(null);
    });

    /// <summary>
    /// Y10: <c>advance d</c>, which stands in a test alone, so that only the build of <c>kurz test</c> emits it: its duration, of less than
    /// zero the run-time error <c>advance-negative</c> at the statement, the crash of the test's actor; then the runtime's <c>Advance</c>,
    /// which moves the clock's offset by it, and where a clock it moves would pass the range of a <c>long</c>, <c>overflow</c> at the
    /// statement (section 4). On every target, as the clock's reads are built there (S25).
    /// </summary>
    private void EmitAdvance(AdvanceStatement a)
    {
        var duration = EmitExpression(a.Duration);
        var negative = fn.Label("advance.negative");
        var counted = fn.Label("advance.counted");
        fn.CondBranch(fn.Value($"icmp sge i64 {duration}, 0"), counted, negative);
        fn.Block(negative);
        Raise(ErrorIds.AdvanceNegative, a.Line);
        fn.Block(counted);
        RaiseUnless(fn.Value($"call i1 {RuntimeFunction("Advance")}(i64 {duration})"), a.Line);
    }

    /// <summary>A comparison's operator as the source writes it, for the failure of a <c>check</c> (F1).</summary>
    private static string Spelled(TokenKind op) => op switch
    {
        TokenKind.EqualEqual => "==",
        TokenKind.NotEqual => "!=",
        TokenKind.Less => "<",
        TokenKind.LessEqual => "<=",
        TokenKind.Greater => ">",
        TokenKind.GreaterEqual => ">=",
        _ => throw new InvalidOperationException($"`{op}` is none of the six comparisons a `check` shows (Y6)"),
    };
}
