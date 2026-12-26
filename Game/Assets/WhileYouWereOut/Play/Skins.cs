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

        static string _home = "", _job = "", _van = "", _voice = "";

        /// <summary>What you wear at home. Until you pick, it's whatever the person on your lot is given.</summary>
        public static string AtHome => Outfits.AtHome(_home, MyLot);

        public static string OnJob => Outfits.OnJob(_job);

        /// <summary>How your van's painted.</summary>
        public static string Van => Outfits.Van(_van);

        static string _onVan = "";

        /// <summary>What's on the one that's yours right now. The crew's looks the way it did for whoever led before you, until nobody's watching.</summary>
        public static string YourVan => Outfits.Van(_onVan != "" ? _onVan : _van);

        /// <summary>The server's word on that. True if it isn't what it was.</summary>
        public static bool HearVan(string skin)
        {
            string was = YourVan;
            _onVan = skin ?? "";
            return YourVan != was;
        }

        /// <summary>The voice they picked, or empty until they do, and the one they have either way.</summary>
        public static string PickedVoice => _voice;
        public static string Voice => Outfits.Voice(_voice, AtHome);

        public static void Wear(string home, string job, string van, string voice)
        {
            if ((van ?? "") != _van) _onVan = "";
            (_home, _job, _van, _voice) = (home ?? "", job ?? "", van ?? "", voice ?? "");
        }

        /// <summary>The material the models' skins are on. Tools and everything else have their own.</summary>
        const string Skin = "character", VanSkin = "van_skin";

        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        /// <summary>Which lot on the street is yours.</summary>
        public static int MyLot { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Materials.Clear();
            MyLot = 0;
            (_home, _job, _van, _voice, _onVan) = ("", "", "", "", "");
        }

        /// <summary>Who lives on a lot. It's always the same person, whoever's looking.</summary>
        public static string Resident(int lot) => Outfits.Resident(lot);

        public static bool IsKid(string skin) => skin.StartsWith("kid_");

        public static GameObject Body(string skin) => skin == Outfits.Krampus ? ModelSet.Current.Find(skin) : IsKid(skin) ? ModelSet.Current.Find(skin.StartsWith("kid_girl") ? "kid_girl" : "kid_boy") :
            skin.StartsWith("female_") && ModelSet.Current.Find("character_female") is GameObject female && female ? female : ModelSet.Current.Find("burglar");

        /// <summary>Puts a skin on a body, or a pair of hands.</summary>
        public static void Dress(GameObject body, string skin)
        {
            string hair;
            (skin, hair) = Outfits.Split(skin);
            // The men's hair is short enough to shave the sides. The women's hangs down past their shoulders, and a masked head's all mask.
            if (hair != "" && !Outfits.IsHat(hair) && skin.StartsWith("male_") && !skin.Contains("burglar")) skin += Shaved;
            Change(body, Skin, skin);
        }

        public static void Paint(Transform van, string skin) => Change(van.gameObject, VanSkin, skin);

        /// <summary>Swaps the material that starts with this name for one with another picture on it.</summary>
        static void Change(GameObject body, string named, string skin)
        {
            foreach (var part in body.GetComponentsInChildren<Renderer>(true))
            {
                var worn = part.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < worn.Length; i++)
                {
                    if (!worn[i] || !worn[i].name.StartsWith(named) || !(Wearing(named, skin, worn[i]) is Material other) || !other) continue;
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

        /// <summary>
        /// A burglar's skin with the mask off (0.8). The squares the mask covers, the face and the hair and the mouth, get the skin around
        /// the eyes, some hair, and lips. Squares count across from the top left: 1 is the skin that shows, 0, 5, and 22 the face, 3 the mouth,
        /// and 4, 19, and 21 the hair.
        /// </summary>
        static Texture2D Unmask(Texture2D skin)
        {
            var copy = RenderTexture.GetTemporary(skin.width, skin.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Graphics.Blit(skin, copy);
            RenderTexture.active = copy;
            var bare = new Texture2D(skin.width, skin.height, TextureFormat.RGB24, false) { name = skin.name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            bare.ReadPixels(new Rect(0, 0, skin.width, skin.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(copy);
            int side = skin.width / 8;
            Color At(int square) => bare.GetPixel(square % 8 * side + side / 2, skin.height - (square / 8 + 1) * side + side / 2);
            void Fill(int square, Color color)
            {
                for (int x = 0; x < side; x++)
                    for (int y = 0; y < side; y++) bare.SetPixel(square % 8 * side + x, skin.height - (square / 8 + 1) * side + y, color);
            }
            Color face = At(1), hair = new Color32(0x3a, 0x2a, 0x1a, 255), lips = Color.Lerp(face, new Color32(0xa0, 0x30, 0x40, 255), 0.6f);
            foreach (int square in new[] { 0, 5, 22 }) Fill(square, face);
            Fill(3, lips);
            foreach (int square in new[] { 4, 19, 21 }) Fill(square, hair);
            bare.Apply(false, true);
            return bare;
        }

        static Material Wearing(string named, string skin, Material plain)
        {
            if (Materials.TryGetValue(skin, out var known) && known) return known;
            // Pearl's no picture. It's the paint on a rich house's car, over the whole van. (0.9)
            if (skin == Outfits.PearlVan) return Resources.Load<Shader>("Prototype/Pearl") is { } shader ? Materials[skin] = new Material(shader) { name = named + " " + skin } : null;
            bool bare = skin.EndsWith(Outfits.Bare);
            string from = bare ? skin.Substring(0, skin.Length - Outfits.Bare.Length) : skin;
            bool shaved = from.EndsWith(Shaved);
            from = shaved ? from.Substring(0, from.Length - Shaved.Length) : from;
            var picture = ModelSet.Current.Skins.Find(t => t && t.name == from);
            if (picture && shaved) picture = Shave(picture);
            if (picture && bare) picture = Unmask(picture);
            return picture ? Materials[skin] = new Material(plain) { name = named + " " + skin, mainTexture = picture } : null;
        }
    }
}
