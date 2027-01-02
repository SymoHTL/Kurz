---
name: two-first-programs-of-dotnet-at-once-can-end-one
description: the first program of the dotnet command in a home makes its files there under a named mutex, and two that start at once in a fresh container can end one of them with `mkdirat ... ENOENT` before it does its work; one short program of dotnet alone before them leaves them nothing to make (run 53134387354, .NET SDK 10.0.405)
metadata:
  type: reference
---

## What happened

The job `speed` builds two trees at once in a container whose home no program has used. In one run of fourteen on
GitHub's runners (53134387354, 2027-01-01) a build ended before it read a project:

    System.IO.IOException: The system cannot open the device or file specified. : 'NuGet-Migrations'. One or more system
    calls failed: mkdirat(98, "/github/home/.dotnet/corefx/Runtime/SharedMemory/.dotnet/shm/session243", ...) == -1; errno == ENOENT;

The run was red, and for a reason that says nothing of the change. 460 pairs of `dotnet nuget locals temp --list` at once, each in a
home of its own on another machine, showed it in none.

## What to do

- Before the first two programs of dotnet that run at once in a fresh home, one runs alone: `dotnet nuget locals temp --list`, a
  quarter of a second. It writes `.local/share/NuGet/Migrations/1`, and where that file stands neither this command nor a `dotnet build`
  takes the mutex (probed 2027-01-01: the directory of the mutex, removed, was not made again).
- A red run of a gate is read for what it says before it counts as a proof by hand: this one was meant to be red, for another reason.

The gate is the self-test of `tools/speed_gate.py`, the case "one program of dotnet runs alone before the two builds". That another tool that
starts two at once does the same: nothing, a `judgment step`.
