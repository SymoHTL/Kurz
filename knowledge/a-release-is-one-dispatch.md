---
name: a-release-is-one-dispatch
description: A release of Kurz is one manual start of the workflow release on main with the version the source names; it builds kurz for three systems, tries each file as a person unpacks it and publishes them with their hashes. What is raised before, what refuses a start, how the files are checked afterwards, and why a fault in a release gets a new number
metadata:
  type: reference
---

The compiler written in Kurz is one file, which holds the sources of the library and of the runtime,
so a release is that file for each system and nothing beside it but the licence.

1. The version stands twice in the source, `CompilerVersion` in `compiler/kz/run.kz` and `<Version>` in
   `compiler/Directory.Build.props`. Where the one there is out, a pull request raises both, and with them the
   lines of the tests that write `kurz --version` out.
2. `gates`, `compiler-windows` and `compiler-arm` are green on the newest commit of `main`, read after
   its push: `gh run list --branch main --limit 3`.
3. `gh workflow run release.yml --ref main -f version=0.1.0` starts it. The job `ready` refuses before anything
   is built, with every reason on a line: another version than the source's, a ref that is not `main`, a
   version whose tag exists, a check of that commit that is not green.
4. `gh run watch <id> --exit-status` waits for it. A build that is red skips the job `publish`, and nothing is out.
5. `gh release download v0.1.0` and `sha256sum -c SHA256SUMS` check the files, and
   `gh attestation verify <file> --repo SymoHTL/Kurz` checks that this repository's workflow built them.

A release that is out stays as it is: others hold its hashes, and a workflow that names one by its hash
ends red where the file behind the name changes. A fault in it is mended on `main` and goes out under the
next number.

**A change to the workflow or the tool is tried before it is merged.** A workflow that starts by hand can be
started only once the default branch has it, so a pull request that changes `.github/workflows/release.yml`,
`tools/release.py`, `compiler/kz/project.kz` or `LICENSE` runs the three builds itself, with their trials, and publishes
nothing. A change of another source is built for release on a start alone.

**What a Linux build asks of a system is read from the file.** A linker takes the newest version of each function
of glibc that the machine has, so the same source can ask for more on a newer machine: on Ubuntu 24.04 `fmod` alone
asked for glibc 2.38, and everything else for 2.34 at most, until the compiler named the first version of it
(issue K1458, [a-linker-takes-the-newest-version-of-a-c-function.md](a-linker-takes-the-newest-version-of-a-c-function.md)).
`objdump -p` lists the versions, and the tool holds the newest to `GLIBC`.

**How long it takes.** On x86-64 Linux the compiler builds itself for release in 156 seconds with one clang, whose
largest process took 992 MB, and the file has 20.7 MB (2027-01-01); built once more by that file it is the
same file, byte for byte.
