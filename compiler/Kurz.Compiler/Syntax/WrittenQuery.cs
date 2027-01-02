using Kurz.Compiler.Text;

namespace Kurz.Compiler.Syntax;

/// <summary>
/// Q10: a query's clauses as its text has them, beside the loops that the parser wrote for a list. The expressions are the nodes that stand in
/// those loops, so that what the checker found for one there is known here.
/// </summary>
internal sealed class WrittenQuery(Parser parser, int line, IReadOnlyList<Parser.Clause> clauses)
{
    public int Line => line;

    public IReadOnlyList<Parser.Clause> Clauses => clauses;

    /// <summary>A name that no program can write.</summary>
    public string Hidden(string what) => parser.Hidden(what);

    /// <summary>The loops of the query with these clauses in the place of its own.</summary>
    public KeywordExpression Write(IReadOnlyList<Parser.Clause> over) => parser.WriteQuery(line, over);

    /// <summary>
    /// What the query over a table is written as, and what of the types around it that rests on, one for each form that its place has it in. A
    /// loop around the query is read until nothing changes any more, and nodes that were written anew each time would each be something new.
    /// </summary>
    public List<(object On, IReadOnlyList<Statement> Statements, IReadOnlyList<Statement> Streamed)> Forms { get; } = [];

    /// <summary>The loops of the query with these clauses, around the body of a <c>for</c> over it.</summary>
    public Block Write(IReadOnlyList<Parser.Clause> over, WrittenLoop loop, Block body) => parser.WriteQueryLoop(line, over, loop.Variable, body, loop.Label);

    /// <summary>What a <c>for</c> over the query is written as; null for a query that no loop runs over.</summary>
    public LoopOverTable? Over { get; set; }

    public WrittenQuery Copy(Func<Expression, Expression> copy) => new(parser, line, [.. clauses.Select(c => Copy(c, copy))]);

    /// <summary>The clause with each of its expressions as <paramref name="copy"/> gives it.</summary>
    public static Parser.Clause Copy(Parser.Clause clause, Func<Expression, Expression> copy)
    {
        Expression? Optional(Expression? e) => e is null ? null : copy(e);
        switch (clause)
        {
            case Parser.FromClause f:
                return f with { Source = copy(f.Source) };
            case Parser.WhereClause w:
                return w with { Condition = copy(w.Condition) };
            case Parser.LetClause l:
                return l with { Value = copy(l.Value) };
            case Parser.JoinClause j:
                return j with { Source = copy(j.Source), Outer = copy(j.Outer), Inner = copy(j.Inner) };
            case Parser.OrderClause o:
                return o with { Keys = [.. o.Keys.Select(k => (copy(k.Key), k.Descending))] };
            case Parser.GroupClause g:
                var group = new Parser.GroupClause(g.Line, [.. g.Keys.Select(k => (k.Name, k.Line, copy(k.Key)))], g.Around);
                group.Values.AddRange(g.Values.Select(v => v with { Value = Optional(v.Value) }));
                return group;
            case Parser.TakeClause t:
                return t with { Count = copy(t.Count) };
            case Parser.SkipClause s:
                return s with { Count = copy(s.Count) };
            case Parser.SelectClause s:
                return s with { Value = copy(s.Value) };
            case Parser.EndClause e:
                return e with { Value = Optional(e.Value), Function = Optional(e.Function) };
            case Parser.ValueClause v:
                return v with { Value = v.Value with { Value = copy(v.Value.Value) } };
            case Parser.TableClause t:
                return t with { Rows = copy(t.Rows), Reads = Values(t.Reads) };
            case Parser.ReadsClause r:
                return r with { Reads = Values(r.Reads) };
            default:
                return clause; // `distinct`
        }

        List<Parser.TableValue> Values(IReadOnlyList<Parser.TableValue> values) => [.. values.Select(v => v with { Value = copy(v.Value) })];
    }
}

/// <summary>
/// Q10: a <c>for</c> over a query over a table. In a block of the store it is <paramref name="Streamed"/>, the query's own loops with the body
/// inside them, and outside of one <paramref name="Listed"/>, a loop over the rows that an actor of the store gave. Only the run knows which.
/// </summary>
internal sealed record LoopOverTable(WrittenLoop Loop, ForInStatement Collection, Block Listed, Block Streamed)
{
    /// <summary>The variable that the tables are a part of, and the path to them, where no code changes it: the tables of one value are in a block together or not at all.</summary>
    public (object Root, string Path)? Store { get; set; }

    /// <summary>The names of the state of the block and of the ways of its tables, which are not <c>null</c> in <see cref="Streamed"/>.</summary>
    public (string Here, string Ways) Names { get; set; }

    /// <summary>What picks one of the two; null before the loop was read, and where a loop around it over the same store did.</summary>
    public IReadOnlyList<Statement>? Statements { get; set; }

    /// <summary>Whether the loop over the list has an error, which the other one, whose body is a copy, has too.</summary>
    public bool Fails { get; set; }
}

/// <summary>Q10: a <c>for</c> over a query, <c>for u in from u in users where ... { }</c>, as its text has it.</summary>
internal sealed record WrittenLoop(WrittenQuery Query, Token Variable, Block Body, string? Label);
