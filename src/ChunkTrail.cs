using UnityEngine;

namespace EffectsPlus;

/// <summary>Leads the trail of the biggest piece of an intercept. It falls just as its ember does.</summary>
internal sealed class ChunkTrail : MonoBehaviour
{
    internal ContrailRibbon Trail;
    internal Vector3 From, Flew;
    internal float Life;
    private float _age;

    private void LateUpdate()
    {
        // Gone when a replay jumps, or with the mod switched off.
        if (!Contrails.Has(Trail)) { Destroy(gameObject); return; }
        _age += Time.deltaTime;
        Vector3 at = From + Flew * _age + Physics.gravity * (0.5f * _age * _age);
        if (at.y > 0f && Trail.Fly(at, 0.6f * Mathf.InverseLerp(Life, 0.5f * Life, _age), Time.time) && _age < Life) return;
        Trail.End();
        Destroy(gameObject);
    }
}
