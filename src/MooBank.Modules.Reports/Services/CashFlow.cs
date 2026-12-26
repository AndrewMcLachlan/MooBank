namespace Asm.MooBank.Modules.Reports.Services;

/// <summary>
/// Money crossing into (positive) or out of (negative) an investment.
/// </summary>
internal readonly record struct CashFlow(DateOnly Date, decimal Amount);
