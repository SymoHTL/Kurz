namespace Kurz.Compiler.Emit;

/// <summary>Y26: the counters of a program that <c>kurz test</c> builds.</summary>
public enum Counts
{
    /// <summary>None, as in every other build.</summary>
    None,

    /// <summary>LLVM's of <c>--coverage</c>, which the emitter writes into the IR (<see cref="Emit.Coverage"/>).</summary>
    Coverage,

    /// <summary>Those clang adds to the IR for <c>--fuzz</c>, one for each edge of a function.</summary>
    Fuzz,
}
