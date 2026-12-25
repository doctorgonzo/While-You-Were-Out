using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The radio in somebody's van: all around you if you're in it, and coming out of the van if you aren't. Everybody hears the same
    /// station at the same moment, whoever's got their hand on the dial.
    /// </summary>
    public sealed class VanRadio
    {
        /// <summary>Of a radio's usual level, with the windows up.</summary>
        public const float FromOutside = 0.6f;

        const float Nearest = 2.5f, Farthest = 20; // meters, from outside
        const float CheckEvery = 5, TooFarOff = 0.25f;

        readonly Transform _on;
        readonly bool _inside;
        AudioSource _source;
        int _station = -1;
        float _nextCheck;

        public VanRadio(Transform on, bool inside) => (_on, _inside) = (on, inside);

        /// <summary>Call it every frame. A station below 0 is off. Part is how much of a radio's usual level. True if it's just been turned to another one.</summary>
        public bool Play(int station, float part, float dt)
        {
            bool turned = false;
            if (station >= 0 && station != _station)
            {
                float volume = 0;
                if (_source)
                {
                    volume = _source.volume;
                    Object.Destroy(_source.gameObject);
                    turned = _inside && volume > 0;
                }
                _station = station;
                _source = Sounds.FlatLoop(Stations.Sound(station), _on);
                _source.volume = volume;
                _source.Stop();
                if (!_inside) (_source.spatialBlend, _source.minDistance, _source.maxDistance) = (1, Nearest, Farthest);
                if (!_inside) _source.transform.localPosition = Vector3.up;
            }
            if (!_source) return false;
            Sounds.Fade(_source, Stations.Sound(_station), station >= 0 ? part : 0, dt, 0.8f);
            if (AudioListener.pause || !_source.isActiveAndEnabled) return turned;
            if (station < 0 && _source.volume <= 0)
            {
                if (_source.isPlaying) _source.Stop();
            }
            else if (!_source.isPlaying || Time.unscaledTime >= _nextCheck && Stations.IsOff(_source, TooFarOff))
            {
                Stations.Catch(_source); // it was playing before you got here
                _nextCheck = Time.unscaledTime + CheckEvery;
            }
            return turned;
        }
    }
}
