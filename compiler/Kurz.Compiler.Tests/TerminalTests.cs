using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on a key of the terminal and on the terminal of the output (S41, S42; design record, section 12) that no corpus case pins, since
/// a case ends with the exit code 0 or a crash, prints into a pipe and starts no program of its own: the terminal gives lines again before a
/// signal ends or stops the program, before it leaves or crashes, for a child, and where a program behind another waits; it is changed
/// again after a stop; a call that <c>NextSignal</c> takes a signal from goes on; what each key sends; a key whose bytes come apart; what a
/// cut read left. On Linux each program makes a terminal by <c>forkpty</c>, starts itself again on it, types there and reads the
/// terminal's mode, so that the mode says when to type; where the mode tells nothing, as of a program that stands behind another, a pause does. On Windows, where
/// these programs are read alone, others make a console of their own.
/// </summary>
public sealed class TerminalTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>
    /// What each program on Linux starts with: the terminal seen from its other end (<c>Seen</c>), the start of the program on it by a line of
    /// the shell, whose <c>$0</c> is the program (<c>Starts</c>), and the two sides, <c>On</c> of the terminal and <c>Drives</c> of it.
    /// </summary>
    private const string Head = """
        extern "C" {
            int forkpty(int* end, byte* name, int* modes, byte* size)
            int execv(byte* path, byte** words)
            int waitpid(int pid, int* status, int options)
            int kill(int pid, int number)
            int tcgetattr(int fd, int* modes)
            int tcsetattr(int fd, int when, int* modes)
            long read(int fd, byte* into, long count)
            long write(int fd, byte* from, long count)
            int close(int fd)
            void _exit(int code)
        }

        // a program on a terminal of its own, seen from the terminal's other end
        class Seen(int End, int Pid) {
            mut string heard = "" // what was read behind the last text that `Hears` found
            mut Bytes held = Bytes() // the last bytes read, a character or an end of a line of which a part may still come

            // the mode of the terminal: whole lines or single keys, and what is typed shown or not
            pub string Mode() {
                mut modes = List<int>()
                for i in 0..<64 {
                    modes.Add(0)
                }

                raw {
                    tcgetattr(End, modes.Pointer)
                }

                gives = (modes[3] & 2) != 0 ? "lines" : "keys"
                shows = (modes[3] & 8) != 0 ? "shown" : "silent"
                return "{gives} {shows}"
            }

            // waits until the program waits for a key
            pub void Keys() {
                start = instant.Now
                while Mode() != "keys silent" {
                    if start.Elapsed > 20s {
                        throw "the program waits for no key"
                    }

                    Environment.Sleep(1ms)
                }
            }

            // gives the terminal its lines back, as a shell does with a program that stopped
            pub void Lines() {
                mut modes = List<int>()
                for i in 0..<64 {
                    modes.Add(0)
                }

                raw {
                    tcgetattr(End, modes.Pointer)
                    modes[3] = modes[3] | 10
                    tcsetattr(End, 0, modes.Pointer)
                }
            }

            pub void Types(string text) {
                typed = text.Bytes
                raw {
                    write(End, typed.Pointer, long(typed.Count))
                }
            }

            pub void Sends(int number) {
                raw {
                    kill(Pid, number)
                }
            }

            // reads what the program writes until `text` stands in it, and gives what came before it
            pub string Hears(string text) {
                while true {
                    at = heard.IndexOf(text)
                    if at != null {
                        before = heard.Substring(0, at)
                        heard = heard.Substring(at + text.Bytes.Count, heard.Bytes.Count - at - text.Bytes.Count)
                        return before
                    }

                    mut some = Bytes()
                    for i in 0..<256 {
                        some.Add(0)
                    }

                    mut count = 0
                    raw {
                        count = int(read(End, some.Pointer, 256))
                    }

                    if count <= 0 {
                        throw "the program ended before `{text}`, with `{heard}`"
                    }

                    held.AddRange(some[0..<count])
                    mut whole = held.Count
                    while whole > 0 && (held[whole - 1] >= 128 || held[whole - 1] == 13) {
                        whole = whole - 1
                    }

                    heard = "{heard}{string.FromUtf8Lossy(held[0..<whole]).Replace("\r\n", "\n")}"
                    mut rest = Bytes()
                    rest.AddRange(held[whole..<held.Count])
                    held = rest
                }
            }

            // waits until the program ends or stops, and tells how
            pub string Ends() {
                mut status = [0]
                raw {
                    waitpid(Pid, status.Pointer, 2)
                }

                low = status[0] & 127
                return low == 0 ? "code {status[0] >> 8}" : low == 127 ? "stopped {status[0] >> 8}" : "signal {low}"
            }
        }

        // this program again on a terminal of its own, there with an argument, started by the shell as `line`
        Seen Starts(string line) {
            mut words = List<Bytes>()
            for word in ["/bin/sh", "-c", line, Environment.Args()[0]] {
                words.Add("{word}\0".Bytes)
            }

            mut end = [-1]
            mut pid = 0
            raw {
                mut each = [long(words[0].Pointer), long(words[1].Pointer), long(words[2].Pointer), long(words[3].Pointer), 0L]
                pid = forkpty(end.Pointer, null, null, null)
                if pid == 0 {
                    execv(words[0].Pointer, Ptr<byte*>(each.Pointer))
                    _exit(126)
                }
            }

            return Seen(end[0], pid)
        }

        string Key() => match Stdin.ReadKey() {
            KeyPress key => "{key.Kind} {key.Char}"
            IoError e => "{e}"
        }

        // from here on the program takes its signals: one that comes before a call waits for it is kept
        void Takes() {
            attempt {
                within 1ms {
                    print(Environment.NextSignal())
                }
            } else {
                Crashed c => print(c.Reason.Kind)
            }
        }

        if args.Count > 0 {
            On(args[0])
        } else {
            Drives()
        }


        """;

    [Fact]
    public void A_signal_that_ends_the_program_in_the_wait_finds_the_lines_given_back() => Ran("""
        void On(string way) {
            print(Key())
        }

        void Drives() {
            for number in [1, 2, 3, 15] {
                seen = Starts("exec \"$0\" on")
                seen.Keys()
                seen.Sends(number)
                print("{seen.Ends()}, {seen.Mode()}")
            }

            for typed in ["\u0003", "\u001C"] {
                seen = Starts("exec \"$0\" on")
                seen.Keys()
                seen.Types(typed)
                print("{seen.Ends()}, {seen.Mode()}")
            }
        }

        """, "terminal-signals", ["signal 1, lines shown", "signal 2, lines shown", "signal 3, lines shown", "signal 15, lines shown", "signal 2, lines shown", "signal 3, lines shown"]);

    /// <summary>
    /// The end by a signal waits for the log lines (section 12, issue K1247) in a wait for a key as well: they are written, the terminal is given
    /// back by the thread that wrote them, and the signal ends the program.
    /// </summary>
    [Fact]
    public void A_signal_that_ends_the_program_in_the_wait_writes_the_log_lines_and_gives_the_lines_back() => Ran("""
        actor Teller {
            pub void Tell() {
                Log.Information("the first")
                Environment.Sleep(20ms)
                for i in 0..<50 {
                    Log.Information("paid order {i}")
                }
            }
        }

        void On(string way) {
            teller = spawn Teller()
            teller.Tell()
            print(Key())
        }

        void Drives() {
            for number in [1, 2, 3, 15] {
                seen = Starts("exec \"$0\" on")
                seen.Keys()
                seen.Sends(number)
                rows = seen.Hears("paid order 49").Split("paid order ").Count
                print("{rows}, {seen.Ends()}, {seen.Mode()}")
            }
        }

        """, "terminal-log-lines", ["50, signal 1, lines shown", "50, signal 2, lines shown", "50, signal 3, lines shown", "50, signal 15, lines shown"], LogWriterTests.Resting.Value);

    /// <summary>Ctrl+C is a signal and no byte that a call would read, so that it ends a program whose thread computes.</summary>
    [Fact]
    public void Ctrl_C_ends_a_program_that_computes_while_a_message_waits_for_a_key() => Ran("""
        actor Reader() {
            pub void Waits() => print(Key())
        }

        void On(string way) {
            reader = spawn Reader()
            send reader.Waits()
            Environment.Sleep(1ms)
            mut n = 0
            while true {
                n = (n + 1) % 1000
            }
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Types("\u0003")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-computes", ["signal 2, lines shown"]);

    /// <summary>The shell stands in front once the program stopped, and lets it go on by <c>fg</c>.</summary>
    [Fact]
    public void Ctrl_Z_stops_the_program_with_the_lines_given_back_and_the_wait_goes_on_behind_it() => Ran("""
        void On(string way) {
            print(Key())
        }

        void Drives() {
            seen = Starts("set -m; \"$0\" on; echo \"stopped $?\"; read x; fg > /dev/null; echo \"ended $?\"")
            seen.Keys()
            seen.Types("\u001A")
            seen.Hears("stopped 148\n")
            print(seen.Mode())
            seen.Types("\n")
            seen.Keys()
            seen.Types("a")
            seen.Hears("Character a\nended 0\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-stops", ["lines shown", "code 0, lines shown"]);

    /// <summary>No handler sees <c>SIGSTOP</c>, so that the shell mends the terminal, and the start after it changes it again.</summary>
    [Fact]
    public void A_wait_goes_on_after_a_stop_that_no_program_sees() => Ran("""
        void On(string way) {
            print(Key())
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Sends(19)
            print("{seen.Ends()}, {seen.Mode()}")
            seen.Lines()
            print(seen.Mode())
            seen.Sends(18)
            seen.Keys()
            seen.Types("a")
            seen.Hears("Character a\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-held", ["stopped 19, keys silent", "lines shown", "code 0, lines shown"]);

    [Fact]
    public void A_program_behind_another_changes_nothing_and_gets_its_key_once_it_stands_in_front() => Ran("""
        void On(string way) {
            print(Key())
        }

        void Drives() {
            seen = Starts("set -m; \"$0\" on & read x; fg > /dev/null; echo \"ended $?\"")
            Environment.Sleep(200ms)
            print(seen.Mode())
            seen.Types("\n")
            seen.Keys()
            seen.Types("a")
            seen.Hears("Character a\nended 0\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-behind", ["lines shown", "code 0, lines shown"]);

    [Fact]
    public void The_end_of_the_program_in_the_wait_gives_the_lines_back() => Ran("""
        actor Leaver() {
            pub void Leaves(string way) {
                Environment.NextSignal()
                if way == "exit" {
                    Environment.Exit(7)
                }

                if way == "fault" {
                    raw {
                        byte* nowhere = null
                        nowhere[0] = 1
                    }
                }
                throw "left"
            }
        }

        void On(string way) {
            Takes()
            leaver = spawn Leaver() on crash escalate
            send leaver.Leaves(way)
            print(Key())
        }

        void Drives() {
            for way in ["exit", "crash", "fault"] {
                seen = Starts("exec \"$0\" {way} 2> /dev/null")
                seen.Keys()
                seen.Sends(1)
                print("{way}: {seen.Ends()}, {seen.Mode()}")
            }
        }

        """, "terminal-ends", ["exit: code 7, lines shown", "crash: code 1, lines shown", "fault: signal 11, lines shown"]);

    [Fact]
    public void A_child_started_in_the_wait_finds_the_terminal_as_it_was_and_the_wait_goes_on_behind_it() => Ran("""
        actor Starter() {
            pub void Starts() {
                Environment.NextSignal()
                Command.New("sh").Args(["-c", "stty -a; echo told"]).Status() else {
                    IoError e => print(e)
                    ExitError e => print(e.Program)
                }
            }
        }

        void On(string way) {
            Takes()
            starter = spawn Starter()
            send starter.Starts()
            print(Key())
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Sends(1)
            told = seen.Hears("told\n")
            print("{told.Contains(" icanon")} {told.Contains(" echo ")}")
            seen.Keys()
            seen.Types("a")
            seen.Hears("Character a\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-child", ["true true", "code 0, lines shown"]);

    /// <summary>S41: a child that the system refuses gives the terminal back at once. The runtime of this test has a <c>fork</c> that fails while a file <c>refused</c> stands there.</summary>
    [Fact]
    public void A_child_the_system_refuses_in_the_wait_leaves_the_terminal_to_the_wait_and_its_lines_to_the_end() => Ran("""
        actor Starter() {
            pub void Starts() {
                Environment.NextSignal()
                Command.New("true").Status() else {
                    IoError => print("refused")
                    ExitError e => print(e.Program)
                }
            }
        }

        void On(string way) {
            Takes()
            starter = spawn Starter()
            send starter.Starts()
            print(Key())
        }

        void | IoError Refused() {
            File.WriteAll("refused", "1".Bytes)
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            Refused() else {
                IoError e => print(e)
            }

            seen.Sends(1)
            seen.Hears("refused\n")
            seen.Keys()
            seen.Types("a")
            seen.Hears("Character a\n")
            print("{seen.Ends()}, {seen.Mode()}")
            File.Delete("refused") else {
                IoError e => print(e)
            }
        }

        """, "terminal-refused", ["code 0, lines shown"],
        ListTests.Edited(("runtime/linux/linux.kz", "            pid = fork()\n", "            pid = open(\"refused\\0\".Pointer, 0) >= 0 ? -1 : fork()\n")));

    [Fact]
    public void A_signal_the_program_was_started_to_ignore_stays_ignored_in_the_wait() => Ran("""
        void On(string way) {
            print(Key())
        }

        void Drives() {
            seen = Starts("trap '' INT TSTP; exec \"$0\" on")
            seen.Keys()
            seen.Types("\u0003\u001Aa")
            seen.Hears("Character a\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-ignored", ["code 0, lines shown"]);

    [Fact]
    public void A_signal_that_a_call_waits_for_goes_to_it_and_the_wait_for_a_key_goes_on() => Ran("""
        actor Waiter() {
            pub void Waits() => print(Environment.NextSignal())
        }

        void On(string way) {
            Takes()
            waiter = spawn Waiter()
            send waiter.Waits()
            print(Key())
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Types("\u0003")
            seen.Hears("Interrupt\n")
            print(seen.Mode())
            seen.Types("b")
            seen.Hears("Character b\n")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-taken", ["keys silent", "code 0, lines shown"]);

    /// <summary><c>EIO</c> is 5 on Linux.</summary>
    [Fact]
    public void A_terminal_that_goes_away_in_the_wait_is_the_error_of_the_system() => Ran("""
        void On(string way) {
            match Stdin.ReadKey() {
                KeyPress => Environment.Exit(1)
                IoError e => Environment.Exit(e.Kind == IoKind.Other ? e.Code : 2)
            }
        }

        void Drives() {
            seen = Starts("trap '' HUP; exec \"$0\" on")
            seen.Keys()
            raw {
                close(seen.End)
            }

            print(seen.Ends())
        }

        """, "terminal-gone", ["code 5"]);

    [Fact]
    public void Each_key_sends_its_bytes_and_bytes_that_are_no_key_are_told_as_other() => Ran("""
        void On(string way) {
            mut key = Key()
            while key != "Character q" {
                print(key)
                key = Key()
            }
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            for typed in ["\r\n", "\t\u001B[Z\u001B[I", "\u007F\u0008", "\u001B[H\u001B[1~\u001B[7~\u001BOH", "\u001B[F\u001B[4~\u001B[8~\u001BOF", "\u001B[2~\u001B[3~\u001B[5~\u001B[6~",
                "\u001B[A\u001BOB\u001B[1;5C\u001B[D", "\u001BOP\u001BOQ\u001BOR\u001BOS\u001B[15~", "\u001B[11~\u001B[12~\u001B[13~\u001B[14~", "\u001B[[A\u001B[[E\u001B[[F",
                "\u001B[17~\u001B[18~\u001B[19~\u001B[20~\u001B[21~\u001B[23~\u001B[24~\u001B[25~", "\u001BOM\u001B\u001B[A", " ~é€😀", "\u0001\u001Bx\u001Bé\u0000"] {
                seen.Keys()
                seen.Types("{typed}|")
                print(seen.Hears("Character |\n").Trim().Replace("\n", ", "))
            }

            // bytes that are no UTF-8: a second byte alone, one that no character starts with, one cut short, a character written with too many bytes, half of a pair
            for typed in [[0x80], [0xFF], [0xC3, 0x61], [0xE0, 0x80, 0x80], [0xED, 0xA0, 0x80], [0xF4, 0x90, 0x80, 0x80]] {
                mut some = Bytes()
                for b in typed {
                    some.Add(byte(b))
                }

                some.Add(0x7C)
                seen.Keys()
                raw {
                    write(seen.End, some.Pointer, long(some.Count))
                }

                print(seen.Hears("Character |\n").Trim().Replace("\n", ", "))
            }

            seen.Keys()
            seen.Types("\u001B")
            print(seen.Hears("\n"))
            seen.Keys()
            seen.Types("q")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-bytes", ["Enter null, Enter null", "Tab null, Tab null, Other null", "Backspace null, Backspace null", "Home null, Home null, Home null, Home null",
            "End null, End null, End null, End null", "Insert null, Delete null, PageUp null, PageDown null", "Up null, Down null, Right null, Left null",
            "F1 null, F2 null, F3 null, F4 null, F5 null", "F1 null, F2 null, F3 null, F4 null", "F1 null, F5 null, Other null, Character F",
            "F6 null, F7 null, F8 null, F9 null, F10 null, F11 null, F12 null, Other null", "Enter null, Escape null, Up null",
            "Character  , Character ~, Character é, Character €, Character 😀", "Other null, Other null, Other null, Other null",
            "Other null", "Other null", "Other null, Character a", "Other null", "Other null", "Other null", "Escape null", "code 0, lines shown"], toolchain.Runtime, ListTests.Fenced);

    /// <summary>With ten seconds in place of the 50 ms after which <c>Escape</c> stands alone, so that no load of the machine passes them.</summary>
    [Fact]
    public void The_bytes_of_a_key_that_come_apart_are_one_key_and_those_a_deadline_cut_are_the_next_calls() => Ran("""
        void On(string way) {
            print(Key())
            attempt {
                within 100ms {
                    print(Key())
                }
            } else {
                Crashed c => print(c.Reason.Kind)
            }

            print(Key())
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Types("\u001B")
            Environment.Sleep(100ms)
            seen.Types("[")
            Environment.Sleep(100ms)
            seen.Types("A\u001B[1")
            print(seen.Hears("\n"))
            print(seen.Hears("\n"))
            seen.Keys()
            seen.Types("5~")
            print(seen.Hears("\n"))
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-apart", ["Up null", "CallTimeout", "F5 null", "code 0, lines shown"],
            ListTests.Edited(("runtime/common/runtime.kz", "long KeyRest() => 50000000\n", "long KeyRest() => 10000000000\n")));

    [Fact]
    public void What_stands_in_the_terminal_when_a_read_of_a_line_is_cut_comes_key_by_key() => Ran("""
        void On(string way) {
            attempt {
                within 100ms {
                    line = Stdin.ReadLine() else { else => "none" }
                    print(line ?? "end")
                }
            } else {
                Crashed c => print(c.Reason.Kind)
            }

            print(Key())
            print(Key())
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Types("ab")
            print(seen.Hears("Character a\nCharacter b\n").Trim())
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-cut", ["abCallTimeout", "code 0, lines shown"], toolchain.Runtime, ListTests.Fenced);

    [Fact]
    public void Two_messages_that_wait_get_a_key_each() => Ran("""
        actor Reader() {
            pub string Waits() => Key()
        }

        void On(string way) {
            one = spawn Reader()
            other = spawn Reader()
            parallel {
                a = one.Waits()
                b = other.Waits()
            }

            print(a == b ? "alike" : "{a}, {b}")
        }

        void Drives() {
            seen = Starts("exec \"$0\" on")
            seen.Keys()
            seen.Types("xy")
            first = seen.Hears("\n")
            print(first == "Character x, Character y" || first == "Character y, Character x")
            print("{seen.Ends()}, {seen.Mode()}")
        }

        """, "terminal-two", ["true", "code 0, lines shown"]);

    [Fact]
    public void The_screen_is_cleared_where_the_output_is_a_terminal_alone() => Ran("""
        void On(string way) {
            print("{Stdin.IsTerminal} {Stdout.IsTerminal} {Stderr.IsTerminal}")
            Stdout.ClearScreen()
            print("behind")
        }

        void Drives() {
            for line in ["exec \"$0\" on", "exec \"$0\" on 2> /dev/null < /dev/null", "\"$0\" on | cat"] {
                print(Starts(line).Hears("behind").Replace("\u001B", "ESC").Replace("\n", " "))
            }
        }

        """, "terminal-screen", ["true true true ESC[HESC[2J", "false true false ESC[HESC[2J", "true false true "]);

    /// <summary>
    /// S42 on Windows: the program starts itself again with a console as its output, whose mode reads no codes; there it reads them, a cleared
    /// screen puts the cursor in the window's first line, and behind its end the mode is as it was.
    /// </summary>
    [Fact]
    public void A_console_reads_the_codes_of_a_terminal_while_the_program_runs() => OnWindows("""
        extern "C" in "kernel32" {
            int FreeConsole()
            int AllocConsole()
            byte* GetStdHandle(uint which)
            int SetStdHandle(uint which, byte* handle)
            byte* CreateFileA(byte* name, uint access, uint share, byte* security, uint way, uint kind, byte* template)
            int GetConsoleMode(byte* console, uint* mode)
            int SetConsoleMode(byte* console, uint mode)
            int GetConsoleScreenBufferInfo(byte* console, short* info)
        }

        uint Mode() {
            mut uint mode = 0
            raw {
                GetConsoleMode(GetStdHandle(4294967285), &mode)
            }

            return mode
        }

        // the line of the window that the cursor stands in
        int Row() {
            mut info = [short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0)]
            raw {
                GetConsoleScreenBufferInfo(GetStdHandle(4294967285), info.Pointer)
            }

            return info[3] - info[6]
        }

        if args.Count > 0 {
            codes = (Mode() & 4) != 0
            before = Row()
            print("a line")
            lower = Row()
            Stdout.ClearScreen()
            Environment.Exit(Stdout.IsTerminal && codes && lower > before && Row() == 0 ? 3 : 4)
        }

        mut told = ""
        raw {
            byte* output = GetStdHandle(4294967285)
            byte* error = GetStdHandle(4294967284)
            FreeConsole()
            AllocConsole()
            SetStdHandle(4294967284, error)
            mut name = "CONOUT$".Bytes
            name.Add(0)
            SetStdHandle(4294967285, CreateFileA(name.Pointer, 3221225472, 3, null, 3, 0, null))
            SetConsoleMode(GetStdHandle(4294967285), 3)
            Command.New(Environment.Args()[0]).Args(["on"]).Status() else {
                ExitError e => told = "{e.Output.Status.Code}"
                IoError e => told = "{e}"
            }

            told = "{told} {Mode() & 4}"
            SetStdHandle(4294967285, output)
        }

        print(told)

        """, "console-codes", "3 0");

    /// <summary>
    /// A1 on a console of Windows (issue K1378): the program starts itself again with a console as its output, which shows a short line and one
    /// of 10,001 bytes, whose byte 8192, where the runtime cuts, stands inside a character, in the code page 437 and in the one of UTF-8. The
    /// console's font decides whether such a character takes one cell or two, so the characters are counted and no cell is named.
    /// </summary>
    [Fact]
    public void A_console_shows_every_character_whatever_its_code_page() => OnWindows("""
        extern "C" in "kernel32" {
            int FreeConsole()
            int AllocConsole()
            byte* GetStdHandle(uint which)
            int SetStdHandle(uint which, byte* handle)
            byte* CreateFileA(byte* name, uint access, uint share, byte* security, uint way, uint kind, byte* template)
            int SetConsoleOutputCP(uint page)
            int GetConsoleScreenBufferInfo(byte* console, short* info)
            int SetConsoleScreenBufferSize(byte* console, uint size)
            int ReadConsoleOutputCharacterW(byte* console, ushort* units, uint count, uint place, uint* read)
        }

        // `count` cells of the console from the start of its line `row` on, each character as its unit of UTF-16
        List<ushort> Cells(int row, int count) {
            mut cells = List<ushort>()
            for i in 1..count {
                cells.Add(0)
            }

            raw {
                mut uint read = 0
                ReadConsoleOutputCharacterW(GetStdHandle(4294967285), cells.Pointer, uint(count), uint(row) * 65536, &read)
            }

            return cells
        }

        // whether the console shows the two lines in the code page `page`
        bool Shown(uint page) {
            mut info = [short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0), short(0)]
            raw {
                SetConsoleOutputCP(page)
                GetConsoleScreenBufferInfo(GetStdHandle(4294967285), info.Pointer)
                if info[1] < 400 {
                    SetConsoleScreenBufferSize(GetStdHandle(4294967285), uint(400 * 65536 + int(info[0]))) // so that nothing scrolls away
                }
            }

            row = int(info[3])
            print("é € ж")
            mut line = TextBuilder()
            line.Append("x")
            for i in 1..5000 {
                line.Append("é")
            }

            print(line.ToString())
            mut accented = 0
            mut others = ""
            for cell in Cells(row, 24000) {
                if cell == 233 {
                    accented = accented + 1
                } else if cell != 32 && cell != 0 {
                    others = "{others} {cell}"
                }
            }

            right = accented == 5001 && others == " 8364 1078 120"
            if !right {
                eprint("code page {page}, {info[0]} by {info[1]} cells, line {row}: {accented} times é, and{others}")
            }

            return right
        }

        if args.Count > 0 {
            first = Shown(437)
            Environment.Exit((first ? 1 : 0) + (Shown(65001) ? 2 : 0))
        }

        mut told = ""
        raw {
            byte* output = GetStdHandle(4294967285)
            byte* error = GetStdHandle(4294967284)
            FreeConsole()
            AllocConsole()
            SetStdHandle(4294967284, error)
            mut name = "CONOUT$".Bytes
            name.Add(0)
            SetStdHandle(4294967285, CreateFileA(name.Pointer, 3221225472, 3, null, 3, 0, null))
            Command.New(Environment.Args()[0]).Args(["on"]).Status() else {
                ExitError e => told = "{e.Output.Status.Code}"
                IoError e => told = "{e}"
            }

            SetStdHandle(4294967285, output)
        }

        print(told)

        """, "console-characters", "3");

    /// <summary>
    /// The command of this compiler on a console of Windows (issue K1402): the report of <c>kurz test</c> on the output and an error that names a
    /// file show each character in the code page 437, which has no sign for the second, and leave that page set. A program gives the command a console and reads its cells.
    /// </summary>
    [Fact]
    public void The_command_shows_every_character_on_a_console_whatever_its_code_page()
    {
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        const string text = """
            extern "C" in "kernel32" {
                int FreeConsole()
                int AllocConsole()
                byte* GetStdHandle(uint which)
                int SetStdHandle(uint which, byte* handle)
                byte* CreateFileA(byte* name, uint access, uint share, byte* security, uint way, uint kind, byte* template)
                int SetConsoleOutputCP(uint page)
                uint GetConsoleOutputCP()
                int ReadConsoleOutputCharacterW(byte* console, ushort* units, uint count, uint place, uint* read)
            }

            // whether the signs stand one behind the other in the cells
            bool Shows(List<ushort> cells, List<int> signs) {
                for i in 0..(cells.Count - signs.Count) {
                    mut same = true
                    for k in 0..<signs.Count {
                        same = same && int(cells[i + k]) == signs[k]
                    }

                    if same {
                        return true
                    }
                }

                return false
            }

            // how the command ended
            string Ran(string file) {
                Command.New("HOST").Args(["DLL", "test", file]).Status() else {
                    ExitError e => return "{e.Output.Status.Code}"
                    IoError e => return "{e}"
                }

                return "0"
            }

            mut told = ""
            raw {
                byte* output = GetStdHandle(4294967285)
                byte* error = GetStdHandle(4294967284)
                FreeConsole()
                AllocConsole()
                SetConsoleOutputCP(437)
                mut name = "CONOUT$".Bytes
                name.Add(0)
                byte* console = CreateFileA(name.Pointer, 3221225472, 3, null, 3, 0, null)
                SetStdHandle(4294967285, console)
                SetStdHandle(4294967284, console)
                told = "{Ran("TESTS")} {Ran("жук.kz")} {GetConsoleOutputCP()}"
                mut cells = List<ushort>()
                for i in 1..8000 {
                    cells.Add(0)
                }

                mut uint read = 0
                ReadConsoleOutputCharacterW(console, cells.Pointer, 8000, 0, &read)
                SetStdHandle(4294967285, output)
                SetStdHandle(4294967284, error)
                // `Grüße` of the report and `жук` of the error
                told = "{told}: {Shows(cells, [71, 114, 252, 223, 101])} {Shows(cells, [1078, 1091, 1082])}"
            }

            print(told)

            """;
        var directory = Directory.CreateTempSubdirectory("kurz-console-").FullName;
        try
        {
            var tests = Path.Combine(directory, "tests.kz");
            File.WriteAllText(tests, "test \"Grüße\" {\n    check(1 == 1)\n}\n");
            var named = text.Replace("HOST", Written(CommandTests.Host), StringComparison.Ordinal).Replace("DLL", Written(CommandTests.Dll), StringComparison.Ordinal).Replace("TESTS", Written(tests), StringComparison.Ordinal);
            var compilation = Builder.Compile(SourceText.FromString("program.kz", named), ["raw", "native"], toolchain.Runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var run = Processes.Capture(toolchain.Build(compilation.Program, "command-console"), [], directory, TimeSpan.FromMinutes(3));
            Assert.Equal((0, "0 1 437: true true\n", ""), (run.Code, run.Output.ReplaceLineEndings("\n"), run.Error));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }

        static string Written(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
    }

    /// <summary>
    /// The write of the runtime for Windows, read in its IR on every system: a console whose code page is not UTF-8 gets units of UTF-16, made
    /// with no flag, so that a byte that is no UTF-8 shows as U+FFFD, in memory that goes back; every other stream, and a console where the
    /// system gives no memory, gets the bytes.
    /// </summary>
    [Fact]
    public void The_runtime_of_windows_writes_a_console_in_utf_16()
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "print(1)\n"), [], Builder.CheckRuntime(Target.Windows), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
        var write = Body(ir, "WriteMade"); // the one call of each write, which `Write` and `WriteSoon` make
        string[] order = ["@GetStdHandle(", "Console", "@GetConsoleOutputCP(", ", 65001", "Memory", "ConsoleWrite", "Release", "@WriteFile("];
        var from = 0;
        foreach (var part in order)
        {
            var place = write.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(place >= 0, $"{part} is not behind the ones before it in\n{write}");
            from = place + part.Length;
        }

        var console = Body(ir, "ConsoleWrite");
        Assert.Contains("@MultiByteToWideChar(i32 65001, i32 0, ", console, StringComparison.Ordinal);
        Assert.Contains("@WriteConsoleW(", console, StringComparison.Ordinal);

        static string Body(string ir, string name)
        {
            var start = System.Text.RegularExpressions.Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{name}\b[^\n]*\{{\n", System.Text.RegularExpressions.RegexOptions.Multiline);
            Assert.True(start.Success, name);
            return ir[start.Index..ir.IndexOf("\n}\n", start.Index, StringComparison.Ordinal)];
        }
    }
    /// <summary>S41 on Windows: the read of a line that a deadline cut goes on in the system, and the keys are its characters.</summary>
    [Fact]
    public void The_line_of_a_cut_read_gives_the_keys_and_the_console_those_after_it() => OnWindows("""
        extern "C" in "kernel32" {
            int FreeConsole()
            int AllocConsole()
            byte* GetStdHandle(uint which)
            int SetStdHandle(uint which, byte* handle)
            byte* CreateFileA(byte* name, uint access, uint share, byte* security, uint way, uint kind, byte* template)
            int WriteConsoleInputW(byte* console, ushort* events, uint count, uint* written)
        }

        raw {
            byte* output = GetStdHandle(4294967285)
            byte* error = GetStdHandle(4294967284)
            FreeConsole()
            AllocConsole()
            SetStdHandle(4294967285, output)
            SetStdHandle(4294967284, error)
            mut name = "CONIN$".Bytes
            name.Add(0)
            SetStdHandle(4294967286, CreateFileA(name.Pointer, 3221225472, 3, null, 3, 0, null))
        }

        void Press(int code, int unit) {
            for down in [1, 0] {
                mut event = [ushort(1), ushort(0), ushort(down), ushort(0), ushort(1), ushort(code), ushort(0), ushort(unit), ushort(0), ushort(0)]
                raw {
                    mut uint written = 0
                    WriteConsoleInputW(GetStdHandle(4294967286), event.Pointer, 1, &written)
                }
            }
        }

        string Key() => match Stdin.ReadKey() {
            KeyPress key => "{key.Kind} {key.Char}"
            IoError e => "{e}"
        }

        // the system still reads the line that the deadline cut: the keys come once its Enter is typed, and the one after it from the console
        attempt {
            within 100ms {
                line = Stdin.ReadLine() else { else => "none" }
                print(line ?? "end")
            }
        } else {
            Crashed c => print(c.Reason.Kind)
        }

        Press(65, 97)
        Press(13, 13)
        print(Key())
        print(Key())
        Press(66, 98)
        print(Key())

        """, "console-line", "CallTimeout", "Character a", "Enter null", "Character b");

    /// <summary>The program behind <see cref="Head"/>, built for this machine, prints <paramref name="lines"/> on one thread and on four, under each of <paramref name="runtimes"/>.</summary>
    private void Ran(string text, string name, string[] lines, params CheckedRuntime[] runtimes)
    {
        string[] threads = ["1", "4"];
        foreach (var (runtime, at) in (runtimes.Length == 0 ? [toolchain.Runtime] : runtimes).Select((r, i) => (r, i)))
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", Head + text), ["raw", "native"], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            if (Builder.HostTarget == Target.Windows)
            {
                return;
            }

            var executable = toolchain.Build(compilation.Program, $"{name}-{at}");
            foreach (var count in threads)
            {
                var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                    new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = "Kurz.Actor=None", ["KURZ_THREADS"] = count });
                Assert.Equal(("", 0), (error, code));
                Assert.Equal(lines, Toolchain.Lines(output));
            }
        }
    }

    /// <summary>A program with a console of its own prints <paramref name="lines"/> on Windows; elsewhere nothing runs.</summary>
    private void OnWindows(string text, string name, params string[] lines)
    {
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        Assert.True(code == 0 && lines.SequenceEqual(output), $"code {code}, printed {string.Join(" | ", output)}, errors {error}");
    }
}
