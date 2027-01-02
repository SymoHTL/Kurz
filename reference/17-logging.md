# 17. Logging

A program logs through `Log`, which every file sees, with C#'s six levels as the names of its functions and Kurz's interpolated string as the template, as
`ILogger`'s surface reads, and each call is a call site with a static record, as Rust's `tracing` gives each of its macros a `Callsite` (§12). Spans that
P8 does not set, a span a program opens itself among them, sinks, the inspector's levels, a `deploy` block's ceiling, `secret-logged` but for an actor's key in
a span, which P8 names, and the instruments of §12 have no rule here.

### P1 (decided, §12) `Log` and its functions

A log call is a call of a function of `Log`, `Log.Information("Paid {order.Id}")`, named after its level: `Log.Trace`, `Log.Debug`,
`Log.Information`, `Log.Warning`, `Log.Error` and `Log.Critical`, and a program's own type named `Log` is `redeclared` (V9) (§12). *(assumed, §12:
C#'s six levels with a function named after each)* A file's own function, variable or parameter `Log` at any level is `redeclared` too, as of
`Environment` (S14), while a member named `Log` of a type, a method or a field, a parameter of a primary constructor among them, is not. In that
type's methods, its properties and its fields' defaults (a constructor declared in a class's body is `not supported`, K14), wherever `Log` alone
reaches a field named `Log`, `Log` before a member reaches it too, so that `Log.Information("a")` calls the field's method `Information`, as C#'s
lookup of a simple name finds a member of the enclosing type first *(decided, §4)* *(assumed: a default, a property
and a field's default read as a method is, as C#'s lookup of a simple name finds a member of the enclosing type in
each)*; `Log` before a member reaches a property named `Log` where `Log` alone reaches it too, and in the default of a field declared before a
field named `Log`, and in any field's default of a type with a property named `Log`, where `Log` alone is `unknown-name`, `Log` before a member is
`unknown-name` too, as C#'s CS0236 refuses an instance member in a field's initializer, where C# refuses more, a field declared before the default
among them, which K7 lets a default read *(assumed, §4: a default)*, while beside a
method named `Log` it stays a log call. In the type's methods and its properties, `Log` alone, `Log()` and `this.Log` reach the member, as K7 reads
a member's name; in a field's default, where K7 reads no `this` and no method or property of the instance, `Log` alone reaches a parameter of the
primary constructor named `Log` and a field named `Log` declared above the default, and is `unknown-name` where the member named `Log` is a field
declared below it, a method or a property, while `this.Log`, and `Log()` for a method named `Log`, are `unknown-name` (K7). A member of `Log` that
names no level, where `Log` before a member is a log call, is `unknown-name` (V10). So is `Log` alone where no member takes its name; and so is a
log function used as a value, `f = Log.Information`. A log call gives nothing: it is a statement, as a call of `print` is, and `x =
Log.Information("a")` is `syntax`, a call with a `void` success used as a value (O10). *(proposed)*

Case: [logging/log-redeclared.kz](../corpus/logging/log-redeclared.kz)
```kurz
data Log(int Level)

print(1)
```

Case: [logging/log-unknown-level.kz](../corpus/logging/log-unknown-level.kz)
```kurz
Log.Verbose("started")
```

Case: [logging/log-call-as-value.kz](../corpus/logging/log-call-as-value.kz)
```kurz
paid = Log.Information("paid")
print(paid)
```

### P2 (decided, §12) The template

The one argument of a log call is its template, a string literal (L6): each hole is an expression
checked as every hole is, and becomes a field of the line named by its text, `{order.Id}` the field
`order.Id`, its value kept with its type (§12). A template that is not a string literal is the
compile error `log-template`. *(assumed, §12: a hole that is no name and no path, `{a + b}`, gives
a field named by its text; `log-template`)* The spaces between a hole's braces and its text are no
part of the field's name, `{ who }` the field `who`. A log call with no argument, or with more than
one, is `argument-mismatch` (D11), whatever its arguments are, `Log.Information(1, "b")` among
them; its one parameter is named `template`, so that `Log.Information(template: "a")` is a log
call; a string literal under another name, `Log.Information(text: "a")`, is `argument-mismatch`;
and the one argument of a call that is no string literal is `log-template` whatever its name,
`Log.Information(text: 1)` among them. *(proposed)*

Case: [logging/template-not-literal.kz](../corpus/logging/template-not-literal.kz)
```kurz
text = "Paid"
Log.Information(text)
```

Case: [logging/template-hole-checked.kz](../corpus/logging/template-hole-checked.kz)
```kurz
Log.Information("Paid {total}")
```

Case: [logging/log-two-arguments.kz](../corpus/logging/log-two-arguments.kz)
```kurz
Log.Information("paid", "now")
```

### P3 (decided, §12) The levels, and a call site that is off

The levels from the lowest are `Trace`, `Debug`, `Information`, `Warning`, `Error` and
`Critical`, and `None` in a filter (P4) is above them all. A call site whose level is below the
level its category is filtered at is off: it runs none of its holes, allocates nothing and writes
nothing, and costs a load of the lowest level any category is on at, a load of the call site's
cached state and a branch, as Rust's `tracing` reads its level and its call site's interest (§12,
(b)). A call site that is on runs each hole once, in its order, and writes its line (P6). Where
nothing is set, the level is `Information`. *(assumed, §12: C#'s six levels, `None` in a filter
and `Information` the default)*

Case: [logging/off-runs-no-hole.kz](../corpus/logging/off-runs-no-hole.kz)
```kurz
int Counted() {
    print("counted")
    return 1
}

Log.Debug("off {Counted()}")
Log.Trace("off {Counted()}")
print("done")
```

### P4 (decided, §12) Where the levels come from

The runtime reads the environment's variable `KURZ_LOG`, `KURZ_LOG="Warning,Orders=Debug"`, as Rust's `RUST_LOG` is read: a level alone
sets the level of every category, and `prefix=level` the level of each category that starts with the prefix, the longest matching prefix
winning, as ASP.NET's `Logging:LogLevel`. A `Logging` part of the program's settings type, with a level for each prefix of a category,
wins where the program declares one (§12); the part and `KURZ_LOG` combine entry by entry (P10). An unknown level or a malformed filter
refuses the start with `log-filter`. *(assumed, §12: `log-filter`)*

No case: a case gives its program no environment and declares no settings type, and its header
holds no line of standard error.

### P5 (decided, §12) `KURZ_LOG`

`KURZ_LOG` is read before the program's first statement, and only by a program with a log call or a
`spawn` in one of its files, as Rust reads `RUST_LOG` only where a subscriber is set up (§12), the
`spawn` so that its filter holds for the line of a crash (U24) *(assumed in §6)*, and by one with an
`attempt`, whose block's crash writes that line too (U46); a message that starts a `per node` actor
(U52) counts as a `spawn` *(both assumed in §6)*. What the template of a keyword (J2) holds counts where
the program uses the keyword, and what a function holds counts whether something calls it or not
*(assumed in §6)*. Its entries are separated by commas, the spaces around an entry left out, and an
empty `KURZ_LOG` is as none. An entry is a level, which sets the level of every category, or
`prefix=level`. A category takes the level of the entry with the longest prefix it starts with, as
.NET's rule selector picks a rule, and else the level of the entries without a prefix, else
`Information`. Level names and prefixes are compared with no regard to the case of a letter, as .NET
compares them, and `None` turns a category off. Any other entry, an unknown level among them, ends the
process before its first statement with the line `error: log-filter (<the entry>)` on standard error and
the exit code 1, as `cpu-lacks-set` refuses a start (R18) (§12). An empty entry is passed over, as
Rust's filter passes it over; of two level entries, or of two entries with one prefix, the last wins; an
entry with a space beside its `=`, `Shop = Debug`, is such another entry, and so is one with nothing
before its `=`, `=Debug`; and a value that is not UTF-8 ends the start with `error: log-filter (not
unicode)`. *(proposed)*

No case: as P4's.

### P6 (decided, §12) The line

By default each event a call site that is on makes is one text line on standard error, with its time, level, category, chain ID,
message and fields (§12); the chain ID stands only in the span of P8, with the actor's parts, where an actor's message runs, and
a line written outside every actor's message holds nothing in their place, but for the line of an actor's crash, which takes the
span of the actor it names whether a message runs or not (P8). The category of a call is the name of the type whose method holds
it, as C#'s `ILogger<T>` names a category by its type, taken with no container (§12): the name as written, `Orders` for a method
of `Orders`. A call in a constructor, in a property or in a field's default takes the name of the type it stands in, as a call in
its method does, and wherever a call stands in a generic type, it takes the type's name without its type arguments, so that every
instance of one generic type shares its category, as .NET's category of `ILogger<T>` leaves them out (§12). The compiler says
`not supported` to a constructor declared in a class's body (K14) and to a generic type (T19). The category of top-level code is
its file's. The message is the template with its holes filled as an interpolation fills them (L6). A line's time is UTC in the
named form of RFC 3339 with milliseconds, and a line break inside a value, a line feed in the message or in a field (P7), is
written as `\n`, so that no value forges a line. Logs build wherever `eprint` builds (A17; §12), Windows among them. The time,
the line break, the category of a type's method and the category of top-level code are decided (§12). A build for
Windows writes a log call's line as a build for Linux does, its time read from the wall clock of S15 (§12), against
`not supported` at a log call there (S11). Top-level code takes in a
function at the top level, its file's name is the name without its folder, and a call in a lambda takes the category of the code
that holds the lambda. *(proposed)*

No case: a case's header holds no line of standard error, and a case that expects output writes
nothing to it.

### P7 (decided, §12) The layout of a line

A line is the time, a space, the level's name as C# writes it, a space, the category, a colon and
a space, the message, and each field as a space, its name, `=` and its value:
`2026-11-05T01:23:45.678Z Information Orders: Paid 17 order.Id=17`, as Rust's
`tracing_subscriber::fmt` lays a line out. The time has three digits of milliseconds. A field of
type `string` stands in double quotes, with `"` and `\` in it after a `\`. A line feed in the
message or in a field is written as `\n`. The category of top-level code is the name of its file
without `.kz`, `main` for `main.kz`. Where lines were dropped (P9), the line `<time> Warning
Kurz.Log: dropped <n> lines` stands before the next line written (§12). A line written while an
actor's message runs holds the span P8 gives it, between the level and the category (P8). The
fields stand in the template's order, a value of any type but `string` is its text (A2 to A16), a
carriage return is written as `\r` and a `\` in the message as `\\`, as Rust's `escape_debug`
writes them, so that a `\n` in a line is a line feed; one dropped line is `dropped 1 line`; and
the line of the dropped lines stands before the next line written whatever level the filter gives
the category `Kurz.Log`. *(proposed)*

No case: as P6's.

### P8 (decided, §12) The chain ID and the actor in a line

A line written while an actor's message runs holds that actor as a span between the level and the category, as Rust's `tracing_subscriber::fmt` writes a span
before the target: the name of the actor's type, then in braces its key or its name where it has one, the node where the program names nodes, and `chain=` with
the chain's ID in 32 hexadecimal digits, lowercase, the text a block's `Crashed.Chain` reads (U30) (§12, assumed there), with ` branch=` and 16 such digits
after it where the message runs in a branch of the chain and not in its first, one a `send` or a statement of a `parallel` block started, or the block of an
`attempt` where its crash left the code running (U17), the size
of a span ID of W3C's trace context *(assumed in §12: the form, the first branch left out, and an `attempt`'s named only then)*, then a colon,
`2026-11-05T01:23:45.678Z Information Cache{key="eu" chain=4bf92f35a1b2c3d4e5f60718293a4b5c}: Orders: Paid 17 order.Id=17`, so that a call in the actor's own
method names its type as the span and as the category (§12). A key or a name is written as a `string` field's value is (P7), and the node stands
there only in a program that names nodes, written as a `string` field's value is *(assumed in §12)*. A key that is a
`secret`, or holds a secret field, is the compile error `secret-logged` at each log call written in the body of such an actor, in its methods, its properties,
its fields' defaults and the lambdas they hold, as the category of a call counts those members, at the call's line, whatever its level, which P3 reads when the
program runs (§12; the calls and their line; the members, at the cost of a check of every member's body in the compiler), every other line written while such an
actor's message runs, a top-level function's, a lambda's written outside that body, or a method's or a property's of another type, writes the key as `[secret]`
(§12), and the line of such an actor's crash writes the key as `[secret]` (§12). A line written outside every actor's message, the top-level code's among them,
holds nothing in their place, the line of an actor's crash aside, which has the span of the actor it names whether a message runs or not; a
line that a function writes while a message runs carries that message's span, its category staying the function's; `print`
writes no span, the line of an actor's crash takes the span of the actor it names (U24), and the line of `Kurz.Log` that names dropped lines takes none.
A build for Windows writes the span as a build for Linux does (§12), the span is read after the level's test (P3), the fields
are named `key`, `node` and `chain`, in that order, a name written under `key` as a key is, and a test's own actor of `kurz test`, which the program does not
declare, writes no span, as the top-level code writes none, and the line of a crash that carries no chain, the `restart-limit` of a supervisor that runs no
message, leaves out the field `chain` alone, its key, its name and its node standing as in any span, and writes the type's name alone, `Sup:`, where no field is
left, as `tracing_subscriber::fmt` writes a span with no field *(assumed in §12)*. The build has no actor with a key or a name and no program that names nodes,
so its span holds the chain alone, and no field on a crash line that carries no chain, `Sup:` (`compiler/README.md`).

No case: as P6's.

### P9 (decided, §12) The writer, and the lines dropped

A line that an actor logs is put into a buffer of the thread that runs the actor, and a writer on the
runtime's pool of threads for blocking calls writes the buffers out, so that no actor waits for
standard error: a full buffer drops the line and counts it, and a line says how many were dropped
(§12). A buffer holds 2500 lines, of 1 MiB together at most, with 128 KiB more for the line of a crash
(U24), and a line of more than 16 KiB stands outside it, of which a thread keeps 16 MiB at most; it
takes the memory of the lines that waited at one time. The first line wakes the writer, which looks at
the buffers again a millisecond after it wrote the last line and then sleeps. The lines stand in the
order of their times, those of an actor in the order it logged them, in whichever thread it went on;
and the line on the dropped lines stands where they are missing, before the line their thread logged
after them, or after the last line written where it logged none. *(assumed, §12)*

A line of `eprint` stands after every line logged before it, and so does one of `print` where standard
output and standard error are one file, one pipe or one terminal, which the runtime asks the system
once: it waits for them to be written as it waits for a full stream (A1). On Windows, two handles count
as one stream where they are the same handle, both a console's, or one open file or pipe, as `2>&1`
gives them. The system answers the last from Windows 10 on; on an older one such handles count as two.
*(assumed, §12)*

Every line that waits is written before the process ends and before an error line (§12): at the
end of the top-level code, at `Environment.Exit`, before the error line of a raise, and, on Linux,
before the error line of a stack that overflowed (U19) and before the signal of a fault in `raw` or C
code ends the process. Where nobody reads standard error, the end of the process waits for 1.5 seconds
at most, and the lines that wait then are lost (§12); before an error line the wait has no bound, as
the write of that line has none *(assumed, §12)*.

`SIGTERM`, `SIGINT` and `SIGHUP` write the lines that wait first and then end the process, which the
process around it sees as that signal and as no exit code (§12). The runtime takes each of the three
over at the first line that goes through a buffer, where the signal has the system's default then: one
that C code handles already, or that is ignored, as under `nohup`, stays so, and a handler that C code
sets afterwards replaces the runtime's, which never takes it back. The code goes on while the lines are
written, for 1.5 seconds at most, and a wait of C code that the system does not start again after a
handler ran can end with `EINTR` then; a second signal in that time changes nothing. The first process
of a container, to which the system gives no signal with its default, ends with the exit code 128 and
the signal's number. On Windows, Ctrl+C, Ctrl+Break, the close of the console, the log-off and the
shutdown wait for the lines so, and go on to the handlers registered before. In a program that takes its
signals (S37) the signal that ends the program writes the lines first as well, `SIGQUIT` among them, and
a program that waited for a key (S41) writes them for `SIGQUIT` too. C's `abort`, `SIGKILL` and a
`SIGQUIT` in any other program end the process at once, with what the writer has not written lost.
*(assumed, §12)*

A program with no actor, and a test of `kurz test`, whose actors run on one thread (U35), writes each line in the
thread that logs, in one call of the system, as `print` writes (A1), and drops none for a full buffer; so do a thread
that C code started and the child of a `fork` whose parent had the writer, which starts no thread, for its deadlines
either (Z15) *(assumed, §12)*. Its cost is a call of the system for each line, which a slow standard error slows, as
in a runtime with no pool of threads (§12).

A failed write to the log's stream counts its lines as dropped (§12) and raises nothing, where a
failed `print` raises `print-failed` (A1). *(assumed, §12: that a failed write raises nothing)* A line
the system takes in part before a write that takes nothing is dropped, and a line feed ends it before
the next line written; a line of the dropped lines that a write took whole is not counted again, the
next one naming only the lines dropped after it; and lines dropped by a failed write after the last
line written are named by no line. *(proposed)*

No case: as P6's.

### P10 (decided, §12) The settings' levels beside `KURZ_LOG`

Where a program declares a `Logging` part of its settings type, which wins (P4), the part and
`KURZ_LOG` combine entry by entry: the part's entry wins for its prefix, and the variable's entries
stand for every prefix the part does not name, as ASP.NET's configuration layers its providers key by
key. The two lists are merged before the program's first statement, and again at each reload that
changes the part, a level the inspector set staying above both (B17), and a category takes its level
from the merged list as P5 takes it, by the longest prefix it starts with, so that an operator turns a
category up or down through `KURZ_LOG` where the part does not name its prefix: beside the part's
`Orders=Warning`, `KURZ_LOG="OrdersAudit=Debug"` gives the category of a type `OrdersAudit` the level
`Debug`, while `Orders` keeps `Warning` (§12). A prefix reads so: `KURZ_LOG` turns a category up or
down where the longest prefix of `KURZ_LOG` that the category starts with is longer than every prefix
of it that the part names, as §12 reads it. *(assumed, §12)* The level without a prefix is one entry of
each list: the part's wins where it declares one, and else the variable's, as ASP.NET's `Default` key
is layered as every other key. *(proposed)*

No case: as P4's.
