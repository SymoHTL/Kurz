---
name: diagram-gate-map
description: Living diagram - every gate, hook, server-side rule and process law of this repository, grouped by where it runs, each with what turns it red or the HAZARD issue that stands in for a gate
metadata:
  type: reference
---

Every node says what fails it, names the HAZARD issue that stands in for a missing gate, or is
labelled a judgment step. A rule of `CLAUDE.md` or of a skill that names a gate names a node of
this map; where another diagram writes "review rule", it means node R5, and a review rule is a
model reading a diff, not a mechanism. The verdicts of the runner (PASS, PARTLY, FAIL, BROKEN,
NOT RUN, N/A) are defined once, in the docstring of `tools/gates.py`.

```mermaid
flowchart TD
    subgraph W["Write time: one agent session"]
        W1["write-time hook, tree_gate.py --hook:
        denies a Write or Edit to a path the allowlist does not hold (under compiler/, since pull request K29 retired the
        design-phase rule: .cs, .csproj, .sln, .props, .targets, .json, .md and .editorconfig files outside bin/, obj/
        and dot-directories, .kz files in compiler/kz/, compiler/programs/NN.txt, compiler/runs/NN.txt and compiler/sessions/NN.txt; under runtime/, .kz files in its directories; under std/, kurzdb/ and json/, .kz
        files at any depth), and every call
        the gate could not judge; inside or outside the repository is decided by the file system's
        identity of directories, so a path spelled in another case is inside where case is ignored.
        It denies by exit 2 and prints no JSON. The command falls back to python3 without the py launcher.
        A call of the tool it does not take, a mistyped --hook among them, is refused through tools/calls.py with exit 2,
        which denies the call, and says why on stderr, which the harness gives the session as the reason of the block
        (the hooks page, read 2026-11-05, in a-hook-denies-by-exit-2-or-by-its-json); a kit.py or a calls.py that does not
        import, and an exception nothing caught, calls.refused's among them, are denied by exit 2 too.
        Not held: a write through a shell command, a hook cut off at its timeout. HAZARD issue 4"]
    end
    subgraph P["Push time: this clone and the forge"]
        P1["pre-push hook, tree_gate.py --pre-push:
        refuses the push when a commit about to be published holds, in a file or in its name, a credential,
        a machine-bound string (an author's address passes in a copyright line of LICENSE only), a text that tells who decided,
        when or in which words (TOLD of tools/kit.py) or a conflict marker,
        or holds a disallowed path, a file that is not UTF-8 text
        or a link or a submodule, when its message holds one of the first four or a workflow-skip literal
        (a GitHub no-reply address passes in a trailer line only, in a tag's message too), when the message of an
        annotated tag it pushes, or of a tag that one points at, holds one of the first four, when a tag points at a
        blob or a tree, when a ref is aimed straight at a blob or a tree, or when the name of a ref it publishes,
        or the name in a tag's own header, holds one of them,
        or when an author, a committer or a tagger has another address than a no-reply one of GitHub's.
        Off until core.hooksPath is set: HAZARD issue 4"]
        P2["future plans in a commit: no gate before the push. HAZARD issue 2"]
        P3["the name beside an author's, a committer's or a tagger's address: judgment step.
        The address GitHub writes into a squash: the setting of the account that merges, read by no gate. HAZARD"]
        P4["GitHub push protection: the forge refuses a push that holds a secret of a pattern it knows.
        Enabled, read 2026-10-02 from the repository's security_and_analysis.
        No gate asserts that it stays on: HAZARD issue 25"]
    end
    subgraph G["CI: workflow gates, on every pull request event and on a push to main"]
        G0["the job self-tests replays the red proofs (G1) and the job suite runs the compiler's suite (G10) in the parts
        PARTS of tools/compiler_gate.py names, each on a runner of its own, beside one another and beside the job speed (G12); the job gates, the one
        required check, runs once they ended, however they ended, reads their results (APART in tools/gates.py) and runs every other gate.
        A job that was skipped or cancelled is a BROKEN gate.
        The run is red on a FAIL, a BROKEN, a NOT RUN,
        on a PARTLY of any gate but merge-checks, and when no gate ran.
        The pull-request gates are N/A only on a push to main; a push to any other branch,
        and a --pr without its number, do not pass as no pull request.
        The job runs the pull request's own copy of every gate: HAZARD issue 16"]
        G1["self-tests: a tool self-test fails, ran no case or contradicts its exit code;
        a tool has no self-test or no recorded red proof; a recorded mutation
        no longer turns its one named case red; fewer tools than the floor; a ledger written back in
        another form than its one (one entry per line, two spaces in, text as it is; --format writes it);
        a replay started inside a self-test that a replay runs, which every self-test it starts is marked for
        (KURZ_RED_PROOF_REPLAY), refused before anything is copied; a call of the tool other than none,
        --format or --self-test alone, which it refuses with the usage and exit 2 before anything is copied or run;
        a tool of tools/calls.py's ROUTED list whose __main__ does not begin by asking calls.refused, which refuses a call
        the tool does not take with the usage and exit 2 before anything runs (issue K156). The replay runs each
        self-test, green and mutated, in a copy of the tree, with its temporary files beside that copy,
        outside the tree a suite reads; both go when the check is done; a copy that could not be removed is named.
        Not seen: a decision that has no case. Node R5, rule tools"]
        G2["tree: disallowed path, credential, machine-bound string, conflict marker, a text that tells who decided, when or in which
        words (a quoted text or a day beside the role in one clause, the number of a comment, the mark of a question's option; the
        same told in other words: node R5, rule every pull request),
        non-UTF-8 file, a link or a submodule, fewer files than the floor.
        A shape counts after the letter of a newline or tab escape too, as a value begins a line in JSON;
        before a push every path of a commit but a deletion is read, and a file turned into a link is refused;
        a file's name is scanned like its content"]
        G3["knowledge: broken INDEX link, entry without INDEX line, hook or frontmatter;
        a store file named in an entry, CLAUDE.md, the review rules or a skill that does not exist;
        a link in a store file (inline or reference-style, outside code, percent-decoded) that, resolved from that
        file in its exact spelling, reaches no entry, file or directory, or leaves the repository;
        nested entry;
        LIVING entry without diagram or update triggers, fewer living entries than their floor;
        expired or future-dated numbers, a TTL over 90 days; a generated block that is empty, or a page
        whose digest is stale: a number, the generated date or the TTL edited by hand
        (a recomputed digest passes: HAZARD issue 18); fewer entries than the floor;
        in the research entries, a finding with no verdict, two, or one in no word of its entry,
        a verdict under no finding, a section of the design record a verdict cites that the record
        does not have, a range of sections written with a dash, which the lint does not read, a repeated,
        open or answered finding that cites none (not what the section says: a judgment step),
        an entry with no finding, findings with no record, or a record with no section, to look their
        sections up in, fewer research entries than their floor"]
        G9["reference: a rule without id, status or the record section it cites;
        a decided, assumed or proposed rule with neither a case nor a reason;
        a case on an open rule; a sample that differs from its corpus file;
        a code block that is neither a case sample nor marked text, or that is never closed;
        a fence indented or made of tildes outside a code block, which the lint would not read (inside one it is content);
        a corpus header that cannot be read, a command line other than `// command: test` among them, or names an unknown rule;
        an error id its table (compile or run-time) does not list, or lists for other rules;
        a table row whose id no case expects, unless it is a run-time row whose no-case note gives the reason none can,
        and such a note on a compile-error row or on a row that a case does expect;
        a row that reads as an error id outside a table headed id, rules, meaning;
        an error-table row that does not read as one; a design record, a chapter or a corpus file that cannot be
        read, missing or not UTF-8, named with what went unchecked;
        a clause, reading, sentence or statement before this one or after this one in the record or a chapter,
        outside a code block, a pointer by position;
        fewer rules or cases than the floors"]
        G10["compiler-tests: the compiler under compiler/ does not build, or a unit test fails;
        no test summary line at all, fewer passed tests than the floor, a skipped test, a non-zero exit with no failed test
        (where the test host ended before its tests did, as on a stack overflow, the gate prints the case each thread read last);
        compiler/NuGet.config missing, without the clear of the inherited sources or without a source mapping;
        a restore outside the lock files (locked mode), an SDK other than the one compiler/global.json pins;
        dotnet missing or out of time; kurz --version, which it prints, exited with another code than 0 (the command
        refused the clang it found or found none, did not start or ran out of time), or exited with 0 and wrote no line
        that names a clang release in the command's one-line form. Read: the output of dotnet test, one summary per
        test project, summed, and printed on a red run into a log that takes every character, first the block of every
        failed test, each cut to a bound of its own, then the last 6000 characters;
        the floor sits above the suite without either corpus theory, so a run that lost one cannot pass.
        In CI a run is of one part, by a filter, held to a floor and a budget of the part's own: each test runs in exactly
        one part, since the part without names takes every test no other part names (a case reads each test's name
        from the sources), and the run names its longest classes, by which the parts are evened out (judgment step), and shows the
        first line each test wrote of itself, the time of the compare of the stages among them, which holds no verdict here.
        The budget of dotnet test and of kurz --version, with what each job that runs the gate spends outside it, ends before that job's limit (a case of the gate's self-test holds it, reading a job with no limit or more than one as a limit of 0; the shares in JOBS are measured by hand from the logs: judgment step), so the job is not cut off before the gate prints what it saw.
        Inside the suite: the walk of every corpus case the checker reads clean, red on a node a code generator reads
        that the checker's record (SemanticModel) holds no entry for, or on fewer than 160 cases or 2,900 entries
        walked; and the runtime under runtime/ with the standard library under std/, embedded in the compiler, red
        on a file the compiler carries other than the tree's, on a file out of its place, on a diagnostic of its check
        for any target, or on a function common/ or std/ calls that a target's directory gives with other parameters
        or another result; a case that expects no error whose `extern "C"` block declares a C function that runtime/ or
        std/ declares for a target the case builds for, with types none of that target's declarations gives it, and
        fewer than ten such declarations in the corpus (`CorpusTests.A_case_declares_a_c_function_as_the_runtime_and_the_standard_library_declare_it`);
        and the corpus runner, whose verdict on a run is the one kurz test gives a case file (CaseRunner.Ended and CaseRunner.Tested of the
        compiler, so that a change of the command changes this gate), which builds every case that expects a run and that the compiler emits with the
        pinned clang and runs it with `KURZ_THREADS` taken away, on the threads U35 gives a program where it is not
        set, a case marked `// threads: 1` on one, a case of `kurz test` with the seed 0 (Y11), one marked
        `// threads: 1` built with its ready actors first in, first out, the cases of a crash and of the blocks of `on crash`, `attempt`,
        `per node` and `parallel` that its list `CrashPathCases` names again on four worker threads (U35), built for tests and built for release (issue K1160), on Linux and on Windows alike, and every case again under the allocator of --allocator fenced, which the toolchain ships and which makes every
        freed block inaccessible, but for
        the cases its list `NotFenced` names, each with why, which that run builds and does not run, the cases its list
        `LinuxCCases` names, which call a function of Linux's C library through `extern "C"`, built and run on Linux
        alone, an entry of that list that expects an error, whose file names no `extern "C"` function or that a build
        for Windows does not lay out being red, and the cases its list `WindowsCCases` names, which call one of
        `kernel32`, on Windows alone in the same way, red on
        output, an exit code or an error line other than the header's, a case its list `OnTheSystem` names failing with
        what of the system its output stands on, `/proc/self/timers`, for `thrown`, `check-failed` and
        `contract-failed` one that does not end in a colon with a line of text after it, for the `index-out-of-range` of a
        case its list `CapacityLines` names one that does not end in a colon with the case's capacity on the line under it
        (X15), an entry of that list that is no `throws` case of `index-out-of-range` the run runs being red, what a case wrote on standard error read
        with the log line of each crash, found wherever it starts (`CaseRunner.CrashLine`), left out where its rules name a crash's,
        U19 to U34, an `attempt`'s, U46 to U50, and what a block that is lent a field and a `fail` make of it, U71 and U72, the crash of a statement of a `parallel` block, Z7, or its stop at a
        `within` block's deadline, Z15, the line of a crash by `call-timeout` left out in a case that expects one, whose
        deadline ends the callee's wait too (U37), and whole for every other case
        (`CaseRunner.LeftOut`) (a warning builds the case and passes, as it
        passes the corpus theory where it is md5-insecure on a line that calls Md5 or move-copies on a line that writes move), on a case that expects an id
        the build raises (CorpusTests.BuildIds, which names asm-refused), which the corpus theory holds to no error of the
        checker and the runner builds, counted in no floor, whose build ends other than with that id alone at the
        header's line, on a case
        the emitter refuses that its list does not name with the emitter's words, on a stale entry, or on fewer
        cases run, by RunTests and RunTestsBeside, which take every second one, than RunFloor in RunTests names for Linux and for Windows, the Linux number the count measured with no margin
        and the Windows number a bound where no count of the Windows job was set, the last count plus the cases a change
        since adds, so that a case that stops being built there can leave it green; the test prints its count beside the number
        (knowledge/the-run-floor-is-measured-not-merged.md), and on Linux on a crash whose trace is empty, holds a line that
        is not a frame, does not end at main or at the cut after a hundred frames, or, in a test build, does not start
        at the error line's place; SelfHostTests, and SelfHostTestsBeside with the longest of its tests, red where stage 1 of the compiler written in Kurz (compiler/kz/)
        gives a corpus case it reads another verdict than this compiler's or the header's, one of an error of the release build by `ir --release` and not by `check` (V5), or a case that throws another
        thrown value's text than this compiler's program of the build the header names, reads fewer cases than its
        one floor, held on every system, fails its own test blocks, does not read `std/std.kz` up to its `retry` as the library with the
        system files of a target, overflows its own stack of 64 MiB on 500 of a construct inside one another, where the main thread has 832 KiB on x86-64 Linux, or builds a program whose run under the fenced allocator or
        behind the count of 64 mebibytes prints other lines than `compiler/runs/` holds of it, or holds more bytes at its end
        after twice its rounds than after its rounds
        (`Stage_1_runs_the_programs_this_suite_runs`, `A_recorded_program_holds_as_many_bytes_after_twice_its_rounds`), or does not give a folder of
        the corpus its verdicts with the grants that its headers name (`Stage_1_runs_a_folder_of_the_corpus_with_the_grants_its_headers_name`), or whose release build does not run on four worker threads as
        the header of a case of `corpus/actors/` or `corpus/parallel/` says
        (`A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads`), or where stage 2, which stage 1 builds of its own source,
        writes other IR than stage 1 for that source or for a case stage 1 reads, or the compare ends past its budget,
        four times the time in which stage 1 wrote its runtime in that run on x86-64 Linux and six times on Windows and on Arm, measured while no other test runs and from the moment stage 1 has written its IRs and its runtime
        (`SelfHostTestsAlone.Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads`), or where the
        collection of that class does not set `DisableParallelization`
        (`SelfHostTestsAlone.The_compare_of_the_stages_runs_beside_no_other_test`); SessionTests, on Linux alone, red where the
        command written in Kurz says, leaves or ends with another thing than a session of compiler/sessions/ holds, where a session
        does not run, or where fewer of them ran than `SessionsFloor` names
        (`The_command_written_in_Kurz_answers_the_sessions`); PackageTests, red where a test block of the
        package kurzdb or json fails under kurz test in the release build, where kurz test runs another number of them than the suite
        names, or where they leave a file, where a type that is no key or no row of kurzdb, or that a document of json has no form
        for, is built or refused with another error or at another line, or where its actors on several threads take a block twice or not at all, or give blocks that end together a force each, and SelfHostTestsBeside
        where stage 1 runs another number of those tests or one of them fails; TraceTests, red on a trace
        other than the one each Linux program pins: its frames, names and lines, the cut and its count, the
        switch KURZ_TRACE=0, the release build with and without --lines, an executable stripped of its symbols
        or of its line tables, and a stack overflow's error line, cut trace and exit code in a test build and a
        release build with and without --lines, with KURZ_TRACE=0, inside the runtime, and a fault outside the
        guard page that the system ends, a trace cut where the reader could not map its pages with a count other than one line a frame, and on a count
        past the cut that reads the file at every frame, whose
        release run with --lines outlasts the 30 seconds of a run (seen 2026-10-29: 288 seconds, the comment in TraceTests);
        the build command's lines and refusals; and the refused write and the refused allocation,
        each with its error line; DataTests, red on a tag wider or narrower than the largest type number among the
        cases needs, two layouts for one union, a value that does not come back out of a union, a block not copied
        before a write, a path assignment that does not evaluate its value first, a static of a type with a base laid
        out as a plain value, an arm of a derived type that misses a value of its base that holds it, a literal arm on
        a union or an else used as a statement that does not run, the text of a thrown value, or a not supported at
        another line or in other words; and EmitterTests on the largest string, red on a join or a string.FromRaw of
        more bytes than the largest int that ends otherwise than in allocation-failed with that count, and on a
        conversion from an unsigned type to a signed one, red on a value above the signed maximum that raises no
        overflow in a test build, and on a function whose first instruction starts a block, which clang refuses
        without the entry block's branch, and on a function without uwtable, or without the inline stack probe on Linux
        or with it on Windows, and on a lock word's wait or wake by another architecture's number of futex, another
        operation or another value, on st_mode read at a byte other than the one its architecture's struct stat holds it
        at, or handed on by a function between the emitted call and that read as another value than its own parameter,
        and on a function of sys that neither file gives whose error names not both files and the function, and on one
        that both give that is taken rather than refused or whose error names not each declaration by its file and line; and
        HttpResponseTests, red on a guarded side of std/ that a queued lambda, class's defaults or constructor reaches,
        named or placed in the line tables at a line other than the statement that made or first needed it; and ListTests, red on a mut field of the
        instance passed as mut in its method that the
        callee's write does not reach, on a list's or a string's block read or written after it was
        freed, under an allocator that makes every freed block inaccessible (a borrow that outlived its source, the
        name an arm binds among the programs), on lists or strings made and dropped that outgrow a system giving
        sixteen pieces, on the number allocation-failed reports, and on a program whose first released class holds a field of
        another class that does not build and run (the flag of a release under way declared twice); and FloatingTests, red on the text of a double or a float that
        differs from what .NET writes, or where .NET's does not read back, from the fewest digits that do, on a
        conversion into an integer type at either end of its range that keeps a value it loses or loses one it
        keeps, in a test and a release build, and on a comparison, a field's equality, a widening, a remainder,
        a list or a hole of them that differs from C#'s; and DecimalTests, red on a sum, a difference, a product, a
        quotient, a remainder, a comparison or a conversion into double, float or long of a decimal that differs
        from System.Decimal's (a zero computed without its sign, and the exact remainder where System.Decimal
        raises), on a double or a float converted into decimal other than its exact binary value rounded, on a
        result beyond the range, a conversion into decimal that loses the value or a division by zero that does
        not raise in a test and a release build, and on a conversion into an integer type that keeps a value it
        loses or loses one it keeps; and TimeTests, red on the text of a duration other than its units from days
        down, on the text of a timestamp other than its instant in UTC as RFC 3339 and chrono write it, on time
        arithmetic or a conversion into the narrow pair beyond the range that does not raise in a test and a
        release build, on one at the edges that does, on a wide value not aligned to 16, and on a widening, a
        comparison, a field, a union, a list or a hole of them that shows another value; and FileTests, red on a
        file that stays open after the last value that holds it let go of it, under a limit of 32 descriptors, on a
        close through one copy that leaves the other open, on a read into a list another value holds that changes
        that value, on a count and a max past the largest int that read before allocation-failed, on a whole file of
        the largest int of bytes (lowered to 20) that is not read whole or one byte more that is, on a read or a
        write in the wrong direction that is not error 9, on a file or a directory whose mode is not 0666 or 0777
        less the umask, on a descriptor opened without close-on-exec, on a directory
        created again that fails, or one created under a file whose error is not NotADirectory, on the text of an
        error without a path, on an address read otherwise than Rust
        reads it, a scope id and a port with a sign among them, on a bind of IPv6's loopback that does not give
        what the machine's kernel gives, the bound address where it holds `::1` and its error elsewhere, on a listener on IPv6's wildcard that a connection of IPv4 does not
        reach where the kernel's dual stack is on, on a write to a connection whose peer closed it that is not
        BrokenPipe, on a write a deadline cut that lands in a file other than its own, and on a build for Windows that does not lay
        out each call on a file and on a socket through the calls of Windows and of Winsock, that links `ws2_32` or reaches a call
        of Winsock in a program that makes no socket, that waits on a socket otherwise than by a poll of the driver of Winsock,
        that submits a poll of a socket to the driver with no call of `PollTaken` before it, gives the socket's slot up other
        than at the poll's packet, or runs a turn of a worker with no look at its port while a poll of its own stands
        (`PollsOut` before `Polled` in `WorkerTurn`), that looks a closed socket's slot up outside the lock of the table of the
        sockets (`UnmarkSocket`), that ends its creation of directories other than at the root of the path's prefix
        (`RootBytes` in `Created`) or with other than -4099, `Other` (the IR of `PollSubmit`, `Completed`, `WorkerTurn`,
        `UnmarkSocket` and `Created`, which no run on Windows holds),
        that sets `IPV6_V6ONLY` on a listener, or that refuses a corpus case a build for Linux builds (`RunCase`, `NotEmitted`,
        one list on every system).
        IntrinsicTests, HashTests and GcmTests, which run SSE4.1, AES, PCLMULQDQ and SHA, the build for native AVX and the build for
        x86-64-v3 its sets, are red on a machine without them, naming the set, IntrinsicTests is red where
        fewer than 20 of the start check's sets read as present or none reads as missing, and IntrinsicTests holds the start check of a build for a named CPU against
        clang's native reading of the machine it runs on: the CPU of the hosted runners is pinned by nothing
        (HAZARD issue 8).
        SecretTests, on x86-64 alone, is red where a comparison and a choice on secrets take another time for bytes that
        differ than for equal ones in each of three runs, or AesGcm or Hmac for one key than for another, with the CPU's instructions
        and without them, and where its measurement does not tell a loop apart that stops
        at the first byte that differs; on every system where an intrinsic takes a secret that its list does not name, and
        where a function of std/ lets go of a secret that its list does not name.
        Not seen: the expectation of a case the compiler does not emit, and of a case the runner lists as not run
        (HAZARD issue 1): the suite checks the front end's and the checker's errors against those headers and runs
        no program of them"]
        G11["unicode-tables: compiler/Kurz.Compiler/Emit/CaseTables.cs, compiler/kz/regex-tables.kz or compiler/kz/case-tables.kz is not what tools/unicode_tables.py writes from
        the Unicode Character Database of the version it pins (`VERSION`), Rust's pin on 2026-10-31; a file of the
        database whose SHA-256 is not the pinned one; a table with fewer entries than its floor; PARTLY, which is red,
        where a file cannot be fetched from unicode.org or its download is cut off, since nothing was compared. A
        fetched file is kept under its hash in the system's temporary directory and read again while the hash holds,
        and fetched again where it cannot be read. Not seen: a move of Rust's pin away from the tool's version
        (HAZARD issue 5)"]
        G12["compiler-speed: the compiler written in Kurz of the change takes more than LIMIT times as long as main's to check
        the same source, the middle one of ROUNDS checks each, in turns on one runner, by the time of the processor; a
        compiler of the two does not build, refuses its own source or runs out of time; a checkout without the commit before
        the one it stands on, whose tree is main's. The source is main's, the change's where its compiler refuses that one, and each
        its own where neither takes the other's, so that a source that only grew can turn it red.
        Runs in the job speed. Not seen: a small loss of each of many changes, and the speed of a built
        program (HAZARD issue 20)"]
        G4["ci-config: a pinned fact of a workflow changed. All six workflows: an action not pinned by commit SHA (flow-style
        steps included), another runner label, any spelling of pip or pipx without hashes, no timeout,
        continue-on-error, a step with an if, an expression inside a run line, a secret read anywhere but the
        env of the job's last step (in any case, behind any literal), a workflow- or job-level env, a job-level
        permissions grant but that of the job publish of release.yml, a job beside services, a job in a container but the jobs of gates.yml
        and the Linux build of release.yml in their image,
        a matrix on any job but the one that runs the parts, since it gives a check other names than the one that is read,
        a step that writes GITHUB_ENV or GITHUB_PATH, a step that checks out or fetches by hand,
        the deciding step with any env key but the pinned ones, a key twice in one mapping.
        gates.yml: an if on self-tests, suite or speed, any if but always() on gates or another list of the jobs it needs (a job
        that a red one skips reports success to the required check), a matrix that is not exactly the parts PARTS names or in
        which a red part ends the others, a result the gates step does not take from the job that ended with it,
        a path filter, any filter on pull_request, a push trigger for any branch but main, a token other than
        contents, issues, packages and pull-requests read (issues for the collection ticket, G8; packages for the image),
        a fifth job, a job that is not in ghcr.io/symohtl/kurz-ci named by its digest and pulled with the job's
        token, or in another image than the others, an SDK step of its own (the image's SDK is the one compiler/global.json pins).
        review.yml: an if, a checkout ref, a concurrency group or permissions other than the pinned ones,
        no start-time step first, the budget anywhere but on the review step,
        a CLI that is not at an exact version.
        compiler-windows.yml: pull_request types other than opened, synchronize, reopened and ready_for_review
        (an edit of the title or the description, which the job does not read, starts no run: issue K787),
        another label than the versioned Windows one on the job windows, an if on it, a matrix that is not exactly the parts,
        a verdict job compiler-windows without always(), without the parts it needs or green on anything but success, a wider token, a third job,
        a checkout that keeps the credential, no SDK step, a second one or one with a version typed in the workflow,
        an env of the compiler step but the part of its leg, an LLVM install that is not the pinned script (the archive checked by its
        SHA-256 before it is unpacked), an LLVM_VERSION of another major than the compiler's Clang.PinnedMajor,
        an LLVM_SHA256 that is no SHA-256, a third variable in the install's env, no cache of the archive
        before the install, or one with another path than llvm-archive under runner.temp, or keyed by another
        release.
        image.yml: triggers other than a push that changes ci/Dockerfile or the workflow, on any branch, and a dispatch;
        a token other than contents read and packages write; an if, a second job, a checkout that keeps the credential;
        a publish step other than the pinned login through standard input, build, push and digest line.
        release.yml: triggers other than a dispatch that names the version and a pull request that changes the workflow,
        tools/release.py, compiler/kz/project.kz or LICENSE; a job but ready, one for each system tools/release.py builds and publish, or one that waits for other jobs than the
        pinned ones; an if anywhere but on publish, whose if is the dispatch alone and calls no status function; a token that writes
        on any job but publish, or a wider one there; a Linux build in another image than the one of gates.yml; an SDK or an LLVM step of
        another shape than that of the Arm and Windows jobs; a build that is not the tool's call for its own system or that hands over
        anything but what was packed; a release whose files are not attested, or another env of the steps ready and publish.
        ci/Dockerfile: a base not named by its digest, a second FROM, an SDK other than compiler/global.json's, a
        download used unchecked (the LLVM key by its fingerprint, the SDK by its SHA-512, gh by its SHA-256), an LLVM
        major that is no number or not the compiler's Clang.PinnedMajor, a compiler that names no such major, or an image
        without LLVM's packages of clang, of its tools, of the runtimes clang links into a program or of lld.
        A workflow file without facts here.
        The hosted images' python3, node, gh and git, the Windows image's zstd and tar, which unpack the LLVM archive,
        and the gates image's python3, git and LLVM point release (its major is the compiler's), are pinned to no
        version: HAZARD issue 15"]
        G5["merge-checks: live rules on main differ from tools/ruleset.json
        or carry a parameter that file does not name, ruleset not active,
        or a read of the rules that the forge refuses. Two settings turn it red only in a local run
        with the owner's login (L1): the bypass list and the auto-merge switch. In CI the job token
        cannot read them, they print NOT CHECKED, the gate ends PARTLY and the run stays green
        for this gate only: a bypass actor added on the server is seen by no CI run. HAZARD issue 7"]
        G6["pr-title: a workflow-skip literal, a credential, a machine-bound string, a text that tells who decided (as in G2) or a conflict marker
        in the title, the description or a commit message of the branch:
        each can become the squash commit on main; and an author or a committer of the branch with another address
        than a no-reply one of GitHub's. A branch with more commits than the forge listed is refused.
        A skip literal in the head commit stops this very job: that head has no gates run,
        and the ruleset holds it as a missing check"]
        G7["pr-breadth: over 15 files, or quality infrastructure touched
        (tools, workflows, review rules, skills, hooks, CLAUDE.md, .gitattributes; a file moved out of it counts),
        without a Blast radius section"]
        G8["pr-findings: a review thread unresolved, or resolved without the edit that answers it;
        on tool, workflow and hook code a written reply also answers. The resolve command of tools/pr_gates.py plans
        the reviewer's threads whose files all changed since the finding's commit, resolves them with --go, and leaves the rest open
        with the reason, a person's reply in the thread and a head the forge still shows as the
        finding's commit among them (self-tests).
        At the review cap (R7) a finding on any file is also answered by a reply from someone who may write here
        that links an open issue labelled review-leftovers, the collection ticket; the gate reads that list only
        at the cap, and the resolve command resolves a thread whose replies all move it (self-tests).
        The cap command of tools/pr_gates.py takes that walk: the section as a comment on the ticket, the replies,
        the resolutions, and refuses, before any write, what knowledge/the-walk-at-the-cap-is-a-command.md lists
        (self-tests).
        The gates job reads that list with issues: read, the one grant of its token beyond the tree and the
        pull request (ci-config pins the grant); a refused read fails the gate closed.
        compiler-arm.yml: another label than the versioned Arm one, a push trigger for any branch but main,
        a pull_request with other types than the Windows job's, an if, a token wider than contents read, a second job,
        a checkout that keeps the credential, no SDK step or one with a version typed in the workflow, an LLVM
        install that is not the pinned script for Linux on Arm
        (the archive checked by its SHA-256 before it is unpacked into /usr/local), an LLVM_VERSION of another
        major than Clang.PinnedMajor, an LLVM_SHA256 that is no SHA-256, no cache of the archive before the
        install or one keyed by another release, and a deciding step that is not the compiler gate's Arm call.
        The gate's verdict is the one of the moment the job ran: resolving a thread starts no run"]
    end
    subgraph C["CI: workflow compiler-windows, on the events of the job gates but an edit of the title or the description"]
        C1["job windows: the gate compiler-tests (G10) in the same parts on the versioned Windows runner label; job
        compiler-windows: red unless every part ended with success.
        Not a required check of the ruleset: a red run holds no merge. HAZARD issue 30"]
    end
    subgraph A["CI: workflow compiler-arm, on pull requests but an edit of the title or the description, and pushes to main"]
        A1["job compiler-arm: the compiler gate's Arm call on the versioned Arm runner label: the tests of the
        actors' stacks, the runtime's check for every target and architecture, the naked function and the switch
        of every pair, a program linked as one from another machine is, signals, links, folder watches and terminals, mathematics, and the corpus cases of the actors, of mathematics and of the hashes, held to their own floor, beside SelfHostTests and SelfHostTestsBeside with their
        one floor, on Arm less one case of an intrinsic of x86-64, and the tests that run Arm's own instructions, the ciphers,
        the hashes and the searches among them; a skipped test is red as in G10.
        Not a required check of the ruleset: a red run holds no merge. HAZARD issue 30"]
    end
    subgraph P["CI: workflow release, a dispatch on main, and pull requests that change it or its tool"]
        P1["job ready, tools/release.py --ready: the source names two versions or none; on a dispatch another version than the
        source's, a ref other than main, a version whose tag exists, or a check of the commit, gates, compiler-windows or
        compiler-arm, whose newest run is not a success"]
        P2["jobs linux-x86-64, linux-arm64 and windows-x86-64, tools/release.py --build: the release writes another IR of the
        compiler's source than the compiler that the C# one built; the file unpacked from its archive names another version, runs a
        small program wrongly, fails a case of the corpus, meets another number of cases than the tree holds or runs fewer than nine in ten;
        on Linux the file asks for a newer glibc than the tool's GLIBC"]
        P3["job publish, tools/release.py --publish: a system's archive missing or a file too many, or a version whose tag exists by
        now; then a call to the forge that failed, and the release read back without a file, with another hash, as a draft, at
        another commit or not at all. Skipped where a build was red"]
        P1 --> P2 --> P3
    end
    subgraph R["CI: workflow review, pull_request_target and dispatch"]
        R1["job review-run: red when the review did not complete. The last line names the kind:
        credential, usage-limit, budget, oversized, base, closed, cap, rules, empty, bad-diff, head-moved,
        wrong-model, bad-output, cli-missing, api, failed, the last also for a post the forge refused,
        a finding above low that landed as a plain note, and a rate limit with no wait left.
        A post's text is made public whole before any cut of it and again after its joins and cuts, and its marker holds no shape its payload does not, so its own guard refuses no paid result whose payload holds none (self-tests, issue K797).
        The files of compiler/programs/, compiler/runs/ and compiler/sessions/ (kit.DATA) count for no limit and are read by no pass; the log, the notes and each prompt name them (self-tests, issue 31).
        Every finding is printed to the log, in UTF-8, before anything is posted; what was found is posted
        and what converged is stored first, so the next run continues. A finding reported on an earlier
        head is told to the model and hides nothing on this head's lines"]
        R2["status review: success only from a review that completed on this head;
        at the pass cap it says NOT converged, and is success all the same: HAZARD issue 17.
        Draft, outside pull request, the Ready event of a head labelled reviewed- plus its own sha, no run:
        stays pending; a skipped job reports a check named review-run, never this status.
        It satisfied the ruleset's pinned app on 2026-10-07 (issue K5 closed; a fact seen once, re-checked by nothing: HAZARD issue 24,
        failing closed: a status the ruleset stopped accepting leaves the merge pending);
        the merge tool reads it from the list of statuses, the endpoint that names the creator, which the combined
        status drops (self-tests: the read of the captured status).
        Any workflow run of this repository can post the same status: HAZARD issue 11"]
        R3["findings: high and medium become threads on the pull request, per file,
        and block through thread resolution, not through the job.
        Lows are collected on the open issue labelled review-lows, in parts, each part a note on the pull request
        first and then a comment on the issue; a part whose post failed is printed in the log, its note withdrawn
        when the comment was refused, or failed otherwise and the issue, read back, does not show it (a note that
        got no answer is read back on the pull request the same way, and one that landed goes on), its file
        reviewed again by the next run, and the run ends red;
        they block nothing: judgment step"]
        R4["the workflow starts at all: GitHub's default rule may block pull_request_target here (whether it
        enforces or only evaluates was not known on 2026-10-02); this repository's event policy allows
        pull_request_target and workflow_dispatch for .github/workflows/review.yml, active since 2026-10-03
        (read 2026-10-09 from the repository's Actions policies, gh api repos/OWNER/REPO/actions/policies).
        Nothing asserts the policy: HAZARD issue 10"]
        R5["review rules, .review/review-rules.yaml of the default branch: one section per surface, the
        section compiler for compiler/, runtime/ and std/, which reads a borrow of the emitter that names no count and
        no refusal of the checker, a change inside an expression that the checker's walk of M7 does not count, a system
        call's number or a byte of a struct the kernel fills, of one architecture, written in runtime/linux/linux.kz, and
        a queued function emitted at another line than the statement that queued it, and a read of a block an actor's
        end frees, after a wait, a call or a turn of the scheduler, whose comment names nothing that keeps it, on one
        thread too, and memory or a descriptor of a handle of the process made in, or missing from, the heap of the
        code that used it first,
        the section the package kurzdb, which reads a page or a head written over a state that an opening can take, a number of
        the file used before it is held against the file, an error of the disk that no caller gets, and a test of a crash
        or of damage with no floor,
        the section the package json, which reads a place in the document used before it is held against its end, an error that
        shows something of the document, a document taken that RFC 8259 does not read, and a value written in another form than before,
        the section design record, which reads a change to the record whose description neither names the research
        finding it meets nor says it meets none (node B4 of the design playbook; the citations are G3's).
        Red: a finding above low that is left unresolved, or resolved without its edit (G8, pr-findings).
        The reviewer is a model that is given one batch of the diff: it can miss a defect, it cannot
        see a file outside its batch nor the part of a line over 4000 characters that its batch leaves out,
        and a breach it rates low opens no thread and holds no merge.
        A rule that names a review rule as its gate has this much; the rest of it is a judgment step"]
        R6["what runs: the workflow file, the reviewer and the rules of the default branch; ci-config pins
        that nothing of the pull request is checked out, and that the job skips the Ready event of a head
        labelled reviewed- plus its own sha, which a completed off-pipeline review of that head adds (every
        other head is reviewed by the run its event starts; a run that started is a bill). A dispatch on
        another ref runs that ref's copy, and the job's if refuses it only in the default branch's copy:
        HAZARD issue 11"]
        R7["review rounds, the cap of one: a round is a run that labelled the pull request;
        a run with files to review, in CI or off the pipeline, puts review-round-n on before its first pass,
        a round whatever follows, but for a run the usage limit ends before any paid pass and a run
        that is the first of its head to end on budget, out of time, each of which takes its own label off again and is no round,
        while the second run of that head on the same account that ends on budget keeps its label and is the round, the head named in the state the reviewer stores; the count is the highest n (kit.review_rounds); at one every run with a file
        the replay cache does not answer ends
        before any pass as cap, in CI with the status review at error naming the cap, on the head the round at the cap
        reviewed too; a run there whose every file replays makes no pass, puts no label on and completes,
        in CI with review at success: no round. The end is inside the job: a job its if skips reports success.
        A --plan without --passes reads the state the CI account stored, as the run in CI does, with --passes the state of its own login,
        as a run off the pipeline does, and says NOT CHECKED, exit 1, never cap, where it reads a state of the CI account
        and the checkout's reviewer is not the default branch's, whatever key that state carries (issue 26).
        Red: self-tests (the count, the label before the first pass, the label taken off at a limit before any paid pass and at
        the first run out of time of a head, and kept at the second, and its refusal, the end and its status, the run that only replays, whose state a plan reads and its NOT CHECKED).
        A label taken off or put on by hand, the reviewer's state comment edited or deleted by hand, the mark of a run
        out of time that one account stored, which a run of the other account does not see, a second issue with the
        collection label, two runs that start at the same moment, and a dry run, which puts on no label: HAZARD issue 41"]
    end
    subgraph M["Merge: server side and the merge tool"]
        M1["ruleset on main: pull request required, squash only, every thread resolved,
        gates and review green on the head, branch up to date,
        no force push, no deletion, nobody bypasses"]
        M2["merge_pr.py: refuses a head other than the one named, a Draft,
        a branch behind its base (at the review cap the refusal says, from the review status of the head,
        whether the round converged on every file, and where it did not or the status does not show it,
        that taking main makes the review of the new head end as cap before any pass, and that the merge needs the owner's choice), armed auto-merge, an unanswered finding (at the review cap a finding
        moved to the collection ticket is answered, R7 and G8),
        a required check that is not success from the app the ruleset pins, a gates that began before a job it reads ended among them (issues K1182, K1366),
        live merge rules that differ from tools/ruleset.json or that it could not read in full,
        a title or description the title gate refuses, an option it does not know.
        --delete-branch gives every open pull request on a merged branch the merged pull request's base,
        and deletes the branch only when the list read again holds none; a deletion by hand skips it: HAZARD issue 14.
        A merge by the button or gh pr merge still meets M1, but not the head pin, the auto-merge check,
        the comparison with the live rules, or the re-check of the title gate and of the answered findings
        at the moment of the merge: HAZARD issue 14"]
        M3["merge_pr.py --over-red: ruleset off for one merge, restored and read back;
        while it is off nothing on the server holds any pull request or a push to main, so the checks
        and the threads are read again once it is off, and a change that reading finds merges nothing (exit 1,
        the gate restored); what changes between that reading and the restore of the ruleset, the merge call
        included, is caught by nobody, so the window is narrowed, not closed, and nothing stops another merge
        or push in it: HAZARD issue 27.
        Exit 3 when the gate was not read back as on, exit 6 when the waiver record is missing.
        The owner approves each item: judgment step, HAZARD issue 3; at the review cap (R7) the
        approval is given for the head the round at the cap reviewed, when that round completed,
        for review and for gates when pr-findings is its one FAIL, conditions the caller reads (judgment
        step). The tool refuses a branch behind its base (M2), so when main moves after the round at the cap
        the branch is brought up to date as a new head, which the owner's approval of that head merges
        over red, or the standing approval for such a head under the conditions the over-red rule of
        CLAUDE.md names; a new head the replay cache answers whole is green and needs none (R7)"]
        M4["title or description edited after the review: the status stays green on text
        the review never read. HAZARD issue 13"]
    end
    subgraph L["Local run: tools/gates.py"]
        L1["the same gates as CI; pull-request gates print NOT RUN without --pr, which is loud and not red;
        with the owner's login merge-checks reads everything and ends PASS"]
        L2["push-hook: core.hooksPath is not .githooks. Red in every clone until it is set"]
    end
    subgraph X["Process: no mechanism"]
        X1["a statement is recorded as decided only after it was decided; a proposal nobody
        decided is recorded as assumed; a question nobody answered goes under Open: judgment step.
        The shape of the record is node R5, rule design record"]
        X2["samples in the design record, and expectations of the corpus cases the compiler does not emit, are
        right: nothing runs them, HAZARD issue 1"]
        X3["wrap-up: lessons promoted out of private memory: HAZARD issue 6"]
        X4["no push that cancels a running review, and none after the round at the cap (R7): judgment step"]
    end
    W --> P --> G --> M
    P --> R --> M
    P --> C
    P --> A
    L -.-> P
```

## Update triggers

- `tools/gates.py` (the `GATES` list, a verdict, `PARTLY_OK`, `APART`) changes: the subgraphs G and L.
- `.github/workflows/gates.yml` (its events) changes: the header of subgraph G; its jobs: G0 and G4; its token's grant: G4 and G8.
- `tools/red_proof.py` or the shape of `tools/red_proofs.json` changes: G1.
- `tools/tree_gate.py`, `.claude/settings.json` (the hook command), `.githooks/pre-push` change:
  W1, P1, G2.
- `tools/kit.py` (ROUND_LABEL, ROUND_CAP, LEFTOVERS_LABEL, `review_rounds`) changes: R7, G8, M2 and M3; `kit.DATA`: W1, P1, G2 and R1; its GATES_READS: G0, G4 and M2.
- `tools/kit.py` (SECRETS, MACHINE, CONFLICT, NOREPLY_TRAILER, the skip literals) changes: P1, G2, G6 and M2;
  W1 reads paths only, so a pattern reaches it nowhere. NOTICE_LINE and `kit.notice_text` change: P1 and G2, which
  read `LICENSE` through them. `kit.scratch` or `kit.writable_then_retry` changes: G1,
  whose replay runs every suite in it; `kit.message_text` changes: P1 and G6, which read commit and tag messages
  through it.
- `tools/lint_knowledge.py` changes a check: G3. `tools/lint_ci.py` changes a fact: G4 and R6.
- `tools/compiler_gate.py` changes (the command, the floor, the parts, a verdict, the config check): G10 and C1; its Arm
  call, filter or floor: A1.
  `compiler/global.json` changes the SDK: G10, whose command reads it from inside `compiler/`, and C1 and A1,
  whose SDK steps install it. A lock file, `compiler/Directory.Packages.props`, `compiler/Directory.Build.props` or
  `compiler/NuGet.config` changes what the gate restores or builds: G10, C1 and A1.
- `tools/speed_gate.py` changes (the limit, the rounds, what it builds and checks, which commit stands for main): G12.
- `tools/unicode_tables.py` changes (the version, a hash, the form of the tables, a floor), or
  `compiler/Kurz.Compiler/Emit/CaseTables.cs`, `compiler/kz/regex-tables.kz` or `compiler/kz/case-tables.kz` does, or how `tools/gates.py` runs the tool: G11.
- `.github/workflows/compiler-windows.yml` (its events, runner or steps) changes: the subgraph C and G4.
  `.github/workflows/compiler-arm.yml` changes: the subgraph A and G4.
- `.github/workflows/release.yml` or `tools/release.py` changes: the subgraph P and G4.
- `tools/lint_reference.py` changes a check: G9 and X2. The emitter emits more of the corpus, or the runner's
  lists change, `CorpusTests.BuildIds` among them: G10 and X2.
- `tools/pr_gates.py` changes a pull-request gate: G6, G7, G8; its `resolve` command plans, and with `--go` resolves, the reviewer's threads that G8 reads as answered by an edit.
- `.github/workflows/review.yml`, `tools/review/review.py` or `.review/review-rules.yaml`
  changes: the subgraph R.
- `tools/ruleset.json` or `tools/merge_pr.py` changes: the subgraph M and G5.
- A HAZARD issue closes or opens: the node that names it, and the table at the end of `CLAUDE.md`.
- A rule in `CLAUDE.md` gains or loses its gate: the node of that gate, or the subgraph X.
