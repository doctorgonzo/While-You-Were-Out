using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Bits of glass flying out of a window that's just been smashed, falling, and gone in a second or so. Only to look at.</summary>
    public sealed class Shards : MonoBehaviour
    {
        const int Count = 24;
        const float Lasts = 1.2f;

        Transform[] _bits;
        Vector3[] _going, _spin;
        float _age, _floor;

        /// <summary>From the middle of the window, out either side of it along away, spread over its width. Floor is how far below that the floor is.</summary>
        public static void Burst(Transform parent, Vector3 middle, Vector3 away, float wide, float floor, Color color)
        {
            var shards = new GameObject("Shards").AddComponent<Shards>();
            shards._floor = -floor;
            shards.transform.SetParent(parent, false);
            shards.transform.localPosition = middle;
            (shards._bits, shards._going, shards._spin) = (new Transform[Count], new Vector3[Count], new Vector3[Count]);
            var across = Vector3.Cross(Vector3.up, away).normalized;
            for (int i = 0; i < Count; i++)
            {
                float size = Random.Range(0.02f, 0.07f);
                var start = across * Random.Range(-wide / 2, wide / 2) + Vector3.up * Random.Range(-0.4f, 0.4f);
                shards._bits[i] = Look.Box("Shard", shards.transform, start, new Vector3(size, size * 0.8f, 0.006f), color, collides: false).transform;
                shards._going[i] = away * (Random.Range(0.6f, 2.6f) * (Random.value < 0.75f ? 1 : -1)) + across * Random.Range(-0.8f, 0.8f) + Vector3.up * Random.Range(-0.2f, 1.4f);
                shards._spin[i] = Random.insideUnitSphere * 720;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age > Lasts)
            {
                Destroy(gameObject);
                return;
            }
            for (int i = 0; i < Count; i++)
            {
                var bit = _bits[i];
                if (bit.localPosition.y <= _floor && _going[i].y < 0) continue; // landed
                _going[i] += Vector3.down * (9.8f * dt);
                bit.localPosition += _going[i] * dt;
                bit.localRotation *= Quaternion.Euler(_spin[i] * dt);
            }
            float fade = Mathf.Clamp01((Lasts - _age) / 0.3f);
            if (fade < 1) transform.localScale = Vector3.one * fade;
        }
    }
}
