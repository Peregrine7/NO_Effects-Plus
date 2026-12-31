using UnityEngine;

namespace EffectsPlus;

/// <summary>The nozzle glows on when a motor has burnt out, and cools as metal does by the light it gives off: fast at first, then ever slower. Looks only.</summary>
internal sealed class HotNozzle : MonoBehaviour
{
    // Kelvins: as the motor stops, and where it can no longer be seen.
    private const float Hottest = 2100f, Coldest = 900f;

    private FlareFlame _point;
    private Transform _nozzle;
    private Unit _unit;
    private float _age, _burns, _cools, _half;

    /// <summary>As a motor lights. The next stage heats the same nozzle again.</summary>
    /// <param name="cools">The seconds that it glows for afterwards.</param>
    internal static void On(Transform body, Unit unit, Vector3 nozzle, Vector3 back, float thrust, float burns, float cools)
    {
        if (thrust <= 0f) return;
        if (!body.TryGetComponent(out HotNozzle hot))
        {
            hot = body.gameObject.AddComponent<HotNozzle>();
            hot._nozzle = new GameObject("EffectsPlus hot nozzle") { layer = body.gameObject.layer }.transform;
            hot._nozzle.SetParent(body, false);
            hot._point = new FlareFlame(hot._nozzle, FlarePatches.Burns());
        }
        hot._half = Mathf.Min(0.009f * MotorFlame.LengthOf(thrust), 0.2f);
        // Behind it, or the missile would cover half.
        hot._nozzle.position = nozzle + back * hot._half;
        (hot._unit, hot._age, hot._burns, hot._cools) = (unit, 0f, burns, cools);
    }

    /// <summary>By the fourth power of how hot it is.</summary>
    /// <param name="time">Since the motor stopped, as a share of the time that it glows.</param>
    internal static float Kelvins(float time) => Hottest * Mathf.Pow(1f + time * (Mathf.Pow(Hottest / Coldest, 3f) - 1f), -1f / 3f);

    private void LateUpdate()
    {
        _age += Time.deltaTime;
        // Under the flame's own bright point until that goes out.
        float since = _age - _burns, cools = _cools * Plugin.NozzleGlowTime.Value;
        bool glows = cools > 0f && since > -0.15f && since < cools && Plugin.On(Plugin.CustomMissileExhausts) && _unit != null && !_unit.disabled;
        float kelvins = glows ? Kelvins(Mathf.Max(since, 0f) / cools) : Coldest;
        // In truth it dims far more, too much for a screen.
        float bright = Mathf.Pow(Mathf.InverseLerp(Coldest, Hottest, kelvins), 1.5f);
        // Up close it is a ball of light behind the missile, and not a hot nozzle.
        float away = NearbyFlare.Away(_nozzle.position);
        bright *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(200f, 500f, away));
        _point.Point(ReentryHeat.Glowing(kelvins), _age, 0.8f * bright * Plugin.MotorFlameBrightness.Value, _half, away, 3f);
    }
}
