using System;

namespace RimScan;

/// <summary>
/// Limits how much work one file can cause. A small file can describe a huge amount of work, for example a million methods
/// that all share one large body. Real mods stay far below the limit.
/// </summary>
internal sealed class Budget
{
    private long left;

    public Budget(long amount) => left = amount;

    /// <param name="amount">Roughly the number of bytes that were read or created.</param>
    public void Spend(long amount)
    {
        left -= amount;
        if (left < 0)
            throw new OutOfBudgetException();
    }
}

internal sealed class OutOfBudgetException : Exception
{
    public OutOfBudgetException() : base("it describes far more work than a file of its size should") { }
}
