using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What people look like. Every skin is a picture with the same layout, so anybody can wear any of them, and the hands
    /// you see in front of you match. The ones that start with female_ go on that body.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Skins
    {
        public const string Burglar = "male_burglar";

        static string _home = "", _job = "";

        /// <summary>What you wear at home. Until you pick, it's whatever the person on your lot is given.</summary>
        public static string AtHome => Outfits.AtHome(_home, MyLot);

        public static string OnJob => Outfits.OnJob(_job);

        public static void Wear(string home, string job) => (_home, _job) = (home ?? "", job ?? "");

        /// <summary>The material the models' skins are on. Tools and everything else have their own.</summary>
        const string Skin = "character";

        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        /// <summary>Which lot on the street is yours.</summary>
        public static int MyLot { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Materials.Clear();
            MyLot = 0;
            (_home, _job) = ("", "");
        }

        /// <summary>Who lives on a lot. It's always the same person, whoever's looking.</summary>
        public static string Resident(int lot) => Outfits.AtHome(null, lot);

        public static GameObject Body(string skin) =>
            skin.StartsWith("female_") && ModelSet.Current.Find("character_female") is GameObject female && female ? female : ModelSet.Current.Find("burglar");

        /// <summary>Puts a skin on a body, or a pair of hands.</summary>
        public static void Dress(GameObject body, string skin)
        {
            string hair;
            (skin, hair) = Outfits.Split(skin);
            // The men's hair is short enough to shave the sides. The women's hangs down past their shoulders, and a masked head's all mask.
            if (hair != "" && skin.StartsWith("male_") && !skin.Contains("burglar")) skin += Shaved;
            foreach (var part in body.GetComponentsInChildren<Renderer>(true))
            {
                var worn = part.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < worn.Length; i++)
                {
                    if (!worn[i] || !worn[i].name.StartsWith(Skin) || !(Wearing(skin, worn[i]) is Material other) || !other) continue;
                    worn[i] = other;
                    changed = true;
                }
                if (changed) part.sharedMaterials = worn;
            }
        }

        const string Shaved = "+shaved";

        /// <summary>A copy of a skin with stubble where the hair was. A skin is 8 by 8 squares of plain color: the head's is the first, and the hair's is the fifth.</summary>
        static Texture2D Shave(Texture2D skin)
        {
            var copy = RenderTexture.GetTemporary(skin.width, skin.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Graphics.Blit(skin, copy);
            RenderTexture.active = copy;
            var shaved = new Texture2D(skin.width, skin.height, TextureFormat.RGB24, false) { name = skin.name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            shaved.ReadPixels(new Rect(0, 0, skin.width, skin.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(copy);
            int side = skin.width / 8, top = skin.height - side;
            var stubble = Color.Lerp(shaved.GetPixel(side / 2, top + side / 2), shaved.GetPixel(4 * side + side / 2, top + side / 2), 0.28f);
            for (int x = 0; x < side; x++)
                for (int y = 0; y < side; y++) shaved.SetPixel(4 * side + x, top + y, stubble);
            shaved.Apply(false, true);
            return shaved;
        }

        static Material Wearing(string skin, Material plain)
        {
            if (Materials.TryGetValue(skin, out var known) && known) return known;
            bool shaved = skin.EndsWith(Shaved);
            string from = shaved ? skin.Substring(0, skin.Length - Shaved.Length) : skin;
            var picture = ModelSet.Current.Skins.Find(t => t && t.name == from);
            if (picture && shaved) picture = Shave(picture);
            return picture ? Materials[skin] = new Material(plain) { name = Skin + " " + skin, mainTexture = picture } : null;
        }
    }
}
