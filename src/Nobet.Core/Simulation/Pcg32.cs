using System.Numerics;

namespace Nobet.Core.Simulation;

/// <summary>
/// Deterministic PCG32 pseudo-random generator so every simulation, benchmark
/// and time-travel replay produces bit-identical sequences across OS and CPUs.
/// </summary>
public sealed class Pcg32
{
    private ulong _state;
    private readonly ulong _inc;

    public Pcg32(ulong seed, ulong sequence = 54u)
    {
        _state = 0;
        _inc = (sequence << 1) | 1u;
        NextUInt();
        _state += seed;
        NextUInt();
    }

    public uint NextUInt()
    {
        ulong oldState = _state;
        _state = unchecked(oldState * 6364136223846793005UL + _inc);
        uint xorshifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
        int rot = (int)(oldState >> 59);
        return BitOperations.RotateRight(xorshifted, rot);
    }

    public double NextDouble() => (NextUInt() >> 8) * (1.0 / (1u << 24));

    public double NextRange(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>Box-Muller normal variate, clamped to [-3.5, 3.5] to keep baseline noise bounded.</summary>
    public double NextGaussian()
    {
        double u1 = Math.Max(1e-7, NextDouble());
        double u2 = NextDouble();
        double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return Math.Clamp(z, -3.5, 3.5);
    }

    public string NextHexId(int hexChars)
    {
        Span<char> chars = stackalloc char[hexChars];
        const string alphabet = "0123456789abcdef";
        int i = 0;
        while (i < hexChars)
        {
            uint v = NextUInt();
            for (int k = 0; k < 8 && i < hexChars; k++, i++)
            {
                chars[i] = alphabet[(int)(v & 0xFu)];
                v >>= 4;
            }
        }
        return new string(chars);
    }
}
