namespace Fellowship.SDK.Models;

/// <summary>
/// The most of an attribute a value multiplies, at each rank, or once where every rank has the same. 0.5 of
/// <c>Spirit</c> is 50% Spirit.
/// </summary>
public sealed record AttributeCap(string Attribute, IReadOnlyList<double> Values);
