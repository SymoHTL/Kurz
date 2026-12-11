using Kurz.Compiler.Syntax;

namespace Kurz.Compiler.Semantics;

public sealed partial class Checker
{
    // ---- the marks that silence a lint (chapter 12, E5 and E6) ---------------------------------------------------------------------

    /// <summary>
    /// E5: the lints no mark silences, in their order, a lint being silenced by every mark that names its id and covers its line, the
    /// lines of the mark's statement or its block (<see cref="AllowMark"/>); then, where <paramref name="judged"/> holds, E6's
    /// <c>allow-unneeded</c> at the line of each mark, once for each id of it that silenced no lint, in the order of the marks and of
    /// their ids (the owner, 2026-12-04, issue 736, comment 7407329705, "Yes, allow-unneeded"; assumed: once for each id, a reading of
    /// "a mark that silences nothing" for a mark of several ids). The caller judges a program with no error and no <c>not supported</c>
    /// alone, since a call an error stops or a construct the build does not read raises no lint (assumed: a reading of the build, as
    /// U59 gives no <c>vouch-unneeded</c> beside a <c>not supported</c>).
    /// </summary>
    private static List<Diagnostic> Silenced(IReadOnlyList<AllowMark> marks, IEnumerable<Diagnostic> lints, bool judged)
    {
        var used = new HashSet<(AllowMark Mark, string Id)>();
        var kept = new List<Diagnostic>();
        foreach (var lint in lints)
        {
            var covering = marks.Where(m => m.Line <= lint.Line && lint.Line <= m.EndLine && m.Ids.Contains(lint.Id)).ToList();
            foreach (var mark in covering)
            {
                used.Add((mark, lint.Id));
            }

            if (covering.Count == 0)
            {
                kept.Add(lint);
            }
        }

        if (judged)
        {
            foreach (var mark in marks)
            {
                foreach (var id in mark.Ids.Distinct().Where(id => !used.Contains((mark, id))))
                {
                    kept.Add(Diagnostic.Warning(LintIds.AllowUnneeded, mark.Line,
                        $"`allow {id}` silences nothing: no `{id}` is raised in its {(mark.Block ? "block" : "statement")}; take the id out (E6)"));
                }
            }
        }

        return kept;
    }
}
