using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The police on their way: a siren that gets louder, then lights, then a car pulling up behind the van.</summary>
    public sealed class PoliceCar : MonoBehaviour
    {
        const float StopsShort = 6.5f; // behind the van

        BreakIn _job;
        AudioSource _siren;
        Light _red, _blue;

        public static PoliceCar Send(BreakIn job, Transform parent)
        {
            var car = new GameObject("Police car").AddComponent<PoliceCar>();
            car._job = job;
            car.transform.SetParent(parent, false);
            var model = HouseView.Model("police_car");
            var body = model ? model : HouseView.Model("car_parked"); // anybody's car, until there's a real one
            if (body) HouseView.AddModel(body, car.transform, Vector3.zero, Color.white);
            else Look.Box("Body", car.transform, Vector3.up * 0.7f, new Vector3(1.8f, 1.3f, 4.4f), Color.white, collides: false);
            Light Lamp(float x, Color color)
            {
                if (!model) Look.Box("Lamp", car.transform, new Vector3(x, 1.45f, 0), new Vector3(0.4f, 0.12f, 0.2f), color, collides: false);
                var lamp = new GameObject("Light").AddComponent<Light>();
                lamp.transform.SetParent(car.transform, false);
                lamp.transform.localPosition = new Vector3(x, 2.2f, 0);
                (lamp.type, lamp.range, lamp.intensity, lamp.color) = (LightType.Point, 26, 60, color);
                return lamp;
            }
            car._red = Lamp(-0.45f, new Color(1, 0.08f, 0.05f));
            car._blue = Lamp(0.45f, new Color(0.1f, 0.2f, 1));
            car._siren = Sounds.Loop("siren", car.transform, Vector3.up * 1.5f);
            (car._siren.minDistance, car._siren.maxDistance, car._siren.dopplerLevel) = (12, Police.SirensFor * Police.Speed + 30, 0.4f);
            car.Update();
            car._siren.Play();
            return car;
        }

        void Update()
        {
            float left = Mathf.Max(0, _job.PoliceAt - _job.Time);
            var van = _job.House.Van.ToUnity();
            // In from one end of the street, on the van's side of the road.
            transform.SetPositionAndRotation(van + Vector3.right * (StopsShort + left * Police.Speed), Quaternion.Euler(0, 270, 0));
            bool red = Time.time * 3 % 1 < 0.5f;
            (_red.enabled, _blue.enabled) = (red, !red);
            if (_job.Over) _siren.volume = Mathf.MoveTowards(_siren.volume, 0, Time.deltaTime);
        }
    }
}
