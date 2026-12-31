using System.Collections;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 8 — cache penetration fix (Part 18).
/// A bit array + k hash functions. "No" is certain, "maybe" means check the cache/DB normally.
/// 2,000,000 bits (250 KB) and 7 hashes give about 1% false positives for 200,000 post IDs.
/// </summary>
public sealed class BloomFilter(int bits = 2_000_000, int hashes = 7)
{
    readonly BitArray _bits = new(bits);
    readonly object _lock = new();
    public int Count { get; private set; }

    public void Add(long id)
    {
        lock (_lock)
        {
            foreach (var i in Indexes(id)) _bits[i] = true;
            Count++;
        }
    }

    public bool MightContain(long id)
    {
        lock (_lock)
        {
            foreach (var i in Indexes(id))
                if (!_bits[i]) return false;      // one 0 bit: definitely not there
            return true;                          // all 1: maybe
        }
    }

    IEnumerable<int> Indexes(long id)
    {
        // double hashing: h1 + k*h2, two cheap independent hashes of the id
        ulong x = (ulong)id;
        ulong h1 = Mix(x ^ 0x9E3779B97F4A7C15UL);
        ulong h2 = Mix(x + 0xC2B2AE3D27D4EB4FUL) | 1;
        for (int k = 0; k < hashes; k++)
            yield return (int)((h1 + (ulong)k * h2) % (ulong)bits);
    }

    static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
