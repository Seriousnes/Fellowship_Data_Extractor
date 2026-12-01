namespace Fellowship.SDK.Models;

/// <summary>
/// The flags of an effect's <c>CRAbsorbEffectComponent</c> that set the factors on its pool when the effect becomes
/// active. A flag the asset leaves out has the constructor's value (build 26320967: 0x144F2EFF0).
/// </summary>
/// <param name="UseAbsorptionMultipliers">
/// The target's <c>IncomingAbsorptionMultiplier</c>, the instigator's <c>OutgoingAbsorptionMultiplier</c> and, for a hero
/// instigator, 1 plus its <c>Expertise</c> multiply the pool.
/// </param>
/// <param name="UseAscensionScaling">The ascension absorb row multiplies the pool.</param>
/// <param name="CasualPowerScaling">
/// The <c>ECRHealAndShieldScaling</c> member: <c>CasterStats</c>, <c>FixedAmount</c> or <c>TargetHealth</c>.
/// </param>
public sealed record AbsorbPool(bool UseAbsorptionMultipliers, bool UseAscensionScaling, string CasualPowerScaling);
