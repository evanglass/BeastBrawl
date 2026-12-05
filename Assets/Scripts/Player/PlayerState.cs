using UnityEngine;

public class PlayerState : MonoBehaviour
{
    [SerializeField]
    private float beastMeter = 0f;
    public float BeastMeter => beastMeter;

    [SerializeField]
    private float consciousness = 100f;

    [SerializeField]
    private int timesLostConsciousness = 0;

    [SerializeField]
    private bool isConscious = true;
    public bool IsConscious => isConscious;

    [SerializeField]
    private bool eliminated = false;
    public bool Eliminated => eliminated;

    private bool shouldRechargeBeastMeter = true;
    private PlayerBeast playerBeast;

    private float IncomingDamageMultiplier => playerBeast != null && playerBeast.ActiveBeetle != null
        ? 1f - Mathf.Clamp01(GameGlobals.Instance.beetleDamageReduction)
        : 1f;

    private void Awake() => playerBeast = GetComponent<PlayerBeast>();

    public void TickState(float deltaTime)
    {
        if (shouldRechargeBeastMeter)
            beastMeter = Mathf.Clamp(beastMeter + deltaTime * GameGlobals.Instance.beastMeterGainRate, 0f, 100f);

        GainConsciousness(deltaTime * GameGlobals.Instance.consciousnessRecoveryRate);
        if (consciousness >= 100f)
        {
            consciousness = 100f;
            if (!isConscious)
            {
                isConscious = true;
            }
        }
    }

    public void GainConsciousness(float amount)
    {
        consciousness += amount;
        if (consciousness >= 100f)
        {
            consciousness = 100f;
            if (!isConscious)
            {
                isConscious = true;
            }
        }

    }

    public void Punch(float amount)
    {
        if (!isConscious)
        {
            return;
        }

        ReduceConsciousness(amount * IncomingDamageMultiplier);
        if (shouldRechargeBeastMeter)
            beastMeter = Mathf.Clamp(beastMeter + GameGlobals.Instance.beastMeterGainPerHit, 0f, 100f);
    }

    // Environmental exposure uses the same KO rules without counting as a landed punch.
    internal void ReduceConsciousness(float amount)
    {
        if (!isConscious) return;
        float consciousnessMultiplier = 1 + timesLostConsciousness * GameGlobals.Instance.consciousnessLossMultiplier;
        LoseConsciousness(amount * consciousnessMultiplier);
    }

    private void LoseConsciousness(float amount)
    {
        consciousness -= amount;
        if (consciousness <= 0f)
        {
            consciousness = 0f;
            timesLostConsciousness++;
            isConscious = false;
        }
    }

    public void KnockOut()
    {
        if (!eliminated)
        {
            Punch(100f);
        }
    }

    internal void ReceiveAssassination()
    {
        float damageMultiplier = IncomingDamageMultiplier;
        if (damageMultiplier >= 1f)
        {
            KnockOut();
            return;
        }

        if (!isConscious || eliminated) return;

        // The bite takes a share of current consciousness, then deals a normal hit.
        LoseConsciousness(consciousness * damageMultiplier);
        Punch(GameGlobals.Instance.punchDamage);
    }

    public void Eliminate()
    {
        eliminated = true;
    }

    public void UnleashBeast()
    {
        beastMeter = 0f;
        shouldRechargeBeastMeter = false;
    }

    public void LeashBeast()
    {
        shouldRechargeBeastMeter = true;
    }

    public void Reset()
    {
        consciousness = 100f;
        timesLostConsciousness = 0;
        isConscious = true;
        eliminated = false;
        beastMeter = 0f;
        shouldRechargeBeastMeter = true;
    }
}
