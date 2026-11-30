namespace Fellowship.SDK.Models;

/// <summary>
/// A <c>CurveFloat</c> asset an ability's graph reads with <c>GetFloatValue</c>, through the instance variable
/// <paramref name="Property"/> of the ability's class default object.
/// </summary>
/// <param name="Property">The instance variable holding the curve.</param>
/// <param name="Asset">The curve asset's name.</param>
/// <param name="Curve">
/// The curve's keys. With <c>RCIM_Constant</c> each key's value holds from its time to the next key's, and a time
/// before the first key has the first key's value.
/// </param>
public sealed record EvaluatedCurve(string Property, string Asset, Curve Curve);
