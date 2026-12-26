#nullable enable annotations
using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What people can wear: one outfit for at home and one for a job. Each is the name of a skin, and the ones that start
    /// with female_ go on that body. A mohawk
    /// or a hat goes after the skin, as in male_punk+mohawk_green or male_dad+hat_fedora: one or the other. Police uniforms aren't here, so nobody gets taken for the police.
    /// </summary>
    public static class Outfits
    {
        public static readonly string[] Home =
        {
            "male_dad", "female_mom", "female_retiree", "male_preppy", "female_aerobics", "male_retiree", "male_punk", "female_business",
            "male_jogger", "female_jogger", "male_nerd", "female_punk", "female_teen", "male_gardener", "female_nurse", "female_gardener",
            "male_pizza_guy", "female_mail_carrier", "male_construction", "male_mailman",
        };

        public static readonly string[] Job =
        {
            "male_burglar", "female_burglar", "male_burglar_red", "female_burglar_purple", "male_burglar_camo", "female_burglar_grey",
        };

        /// <summary>Who somebody can say they're from, for a burglar whose victim is home. These can't be picked. They're put on for the job.</summary>
        public static readonly string[] Companies = { "gas", "electric", "cable" };

        /// <summary>The company's uniform, on whichever body they have.</summary>
        public static string Uniform(string? job, string company) => (OnJob(job).StartsWith("female_", StringComparison.Ordinal) ? "female_" : "male_") + company + "_worker";

        static bool IsUniform(string? outfit)
        {
            foreach (string company in Companies)
                if (outfit == "male_" + company + "_worker" || outfit == "female_" + company + "_worker") return true;
            return false;
        }

        /// <summary>The colors a mohawk comes in. Without one, it's whatever hair comes with the outfit.</summary>
        public static readonly string[] Mohawks = { "mohawk_green", "mohawk_pink", "mohawk_red", "mohawk_blue", "mohawk_yellow", "mohawk_black" };

        /// <summary>What there is to wear on a head. Each is the name of its model.</summary>
        public static readonly string[] Hats =
        {
            "hat_ballcap", "hat_trucker", "hat_beanie", "hat_pompom", "hat_newsboy", "hat_beret", "hat_fedora", "hat_porkpie", "hat_cowboy", "hat_bucket",
            "hat_fishing", "hat_hunting", "hat_trapper", "hat_golf_visor", "hat_sweatband", "hat_bandana", "hat_sunhat", "hat_headscarf", "hat_pillbox", "hat_rollers",
        };

        public static bool IsHat(string? hair) => Array.IndexOf(Hats, hair) >= 0;

        /// <summary>What their lines off the wheel are said in: a man's, low and high, and then a woman's, low and high. The recordings are named for them, in the order they came.</summary>
        public static readonly string[] Voices = { "a", "b", "d", "c" };

        /// <summary>Whether it's one of the women's.</summary>
        public static bool IsWomans(string voice) => voice == "c" || voice == "d";

        /// <summary>The one they picked, or until they do, whichever goes with who they are at home.</summary>
        public static string Voice(string? picked, string? home) => Array.IndexOf(Voices, picked) >= 0 ? picked! : home != null && home.StartsWith("female_", StringComparison.Ordinal) ? "c" : "a";

        /// <summary>What a van can be painted like. Everybody starts with the first one.</summary>
        public static readonly string[] Vans =
        {
            "van_skin_dave_and_son", "van_skin_kettel", "van_skin_bug_b_gone", "van_skin_mr_fix_it", "van_skin_golden_fleece",
            "van_skin_lanturn", "van_skin_midnight_rider", "van_skin_party_lion", "van_skin_statik", "van_skin_undertone", "van_skin_snek_nation", PearlVan,
        };

        /// <summary>Pearl paint all over. It's bought with the game's own money, so it has nothing to do with premium. (0.9)</summary>
        public const string PearlVan = "van_pearl";

        public static bool CanDrive(string? van) => Array.IndexOf(Vans, van) >= 0;

        public static string Van(string? picked) => CanDrive(picked) ? picked! : Vans[0];

        /// <summary>The skin, and the mohawk or the hat, or an empty string. A face that's showing stays with the skin.</summary>
        public static (string skin, string hair) Split(string outfit)
        {
            if (outfit.EndsWith(Bare, StringComparison.Ordinal))
            {
                var (masked, on) = Split(outfit[..^Bare.Length]);
                return (masked + Bare, on);
            }
            int plus = outfit.IndexOf('+');
            return plus < 0 ? (outfit, "") : (outfit.Substring(0, plus), outfit.Substring(plus + 1));
        }

        public static string Join(string skin, string hair) => hair == "" ? skin : skin + "+" + hair;

        static bool Has(string[] skins, string? outfit)
        {
            if (string.IsNullOrEmpty(outfit)) return false;
            var (skin, hair) = Split(outfit!);
            return Array.IndexOf(skins, skin) >= 0 && (Array.IndexOf(Mohawks, hair) >= 0 || IsHat(hair) || outfit == skin);
        }

        /// <summary>How many of the first ones people are given before they've picked. Nobody starts out in a work uniform.</summary>
        const int Given = 16;

        public static bool CanWear(string home, string job) => Has(Home, home) && Has(Job, job);

        /// <summary>What they picked, or what whoever lives on this lot wears until they do.</summary>
        public static string AtHome(string? picked, int lot) => Has(Home, picked) ? picked! : Business.On(lot) is { } shop ? shop.ClerkOn(lot) : Home[Math.Max(0, lot) % Given];

        /// <summary>Whoever lives on a lot nobody's bought, always in the same thing. One in three of them has a hat on.</summary>
        public static string Resident(int lot)
        {
            string plain = AtHome(null, lot);
            return Business.On(lot) != null || lot < 0 || lot % 3 != 1 ? plain : Join(plain, Hats[lot * 7 % Hats.Length]);
        }

        public static string OnJob(string? picked)
        {
            bool bare = picked != null && picked.EndsWith(Bare, StringComparison.Ordinal);
            string? plain = bare ? picked![..^Bare.Length] : picked;
            return (Has(Job, plain) || IsUniform(plain) ? plain! : Job[0]) + (bare ? Bare : "");
        }

        /// <summary>A mall Santa gone wrong. One of our own burglars, and nobody can pick it. (docs/plan-santa.md)</summary>
        public const string BadSanta = "male_bad_santa";

        /// <summary>Not somebody in a costume. He has a body, a skeleton, and moves of his own. (docs/plan-santa.md)</summary>
        public const string Krampus = "krampus";

        /// <summary>What they put on everybody they lock up, on whichever body they have. Nobody can pick it, and it's gone once they're out. (docs/plan-jailbreak.md)</summary>
        public static string Inmate(string? home) => home != null && home.StartsWith("female_", StringComparison.Ordinal) ? "female_inmate" : "male_inmate";

        /// <summary>
        /// Out of a locker in the staff room at the jail, on whichever body they have. It never leaves the building, so nobody's ever taken for the
        /// police out on the street. (docs/plan-jailbreak.md, step 2)
        /// </summary>
        public static string Stolen(string? home) => home != null && home.StartsWith("female_", StringComparison.Ordinal) ? "female_police_officer_1" : "male_police_officer_1";

        static bool IsStolen(string? outfit) => outfit is "male_police_officer_1" or "female_police_officer_1";

        static bool IsInmate(string? outfit) => outfit is "male_inmate" or "female_inmate";

        /// <summary>What whoever's on a tape was wearing, which can be something only one of ours has.</summary>
        public static string OnTape(string? outfit) => outfit == BadSanta || outfit == Krampus ? outfit! : OnJob(outfit);

        /// <summary>The burglar outfit with the face showing, for anybody with no ski mask on their belt. (0.8)</summary>
        public const string Bare = "+bare";

        /// <summary>What they rob in: their outfit, with their face showing unless there's a ski mask on the belt they packed. A uniform's a uniform.</summary>
        public static string Unmasked(string outfit, string belt)
        {
            if (IsUniform(outfit) || outfit.EndsWith(Bare, StringComparison.Ordinal)) return outfit;
            var tools = new System.Collections.Generic.Dictionary<string, int>();
            Toolbelt.Read(belt, tools);
            return Toolbelt.Count(tools, Toolbelt.SkiMask) > 0 ? outfit : outfit + Bare;
        }

        /// <summary>Whatever the server says somebody has on, if it's something there is: their own clothes, a job outfit or a uniform.</summary>
        public static string Worn(string? outfit) =>
            Has(Home, outfit) || Has(Job, outfit) || IsUniform(outfit) || IsInmate(outfit) || IsStolen(outfit) || outfit != null && outfit.EndsWith(Bare, StringComparison.Ordinal) && Has(Job, outfit[..^Bare.Length]) ? outfit! : Home[0];

        // Without premium: one outfit for at home and one for a job, in either body, no mohawks or hats, and the first van.
        // Which ones are placeholders until they're picked.
        public static readonly string[] FreeHome = { "male_dad", "female_mom" }, FreeJob = { "male_burglar", "female_burglar" };

        /// <summary>Whether somebody without premium could have these on.</summary>
        public static bool IsFree(string home, string job, string? van) =>
            Array.IndexOf(FreeHome, home) >= 0 && Array.IndexOf(FreeJob, job) >= 0 && (van == null || van == Vans[0] || van == PearlVan);

        /// <summary>The free ones in the same body as what they'd picked. A woman's outfit stays a woman's, and pearl paint stays on.</summary>
        public static (string home, string job, string van) Plain(string? home, string? job, string? van = null)
        {
            static bool Female(string? outfit) => outfit != null && outfit.StartsWith("female_", StringComparison.Ordinal);
            return (FreeHome[Female(home) ? 1 : 0], FreeJob[Female(job) ? 1 : 0], van == PearlVan ? PearlVan : Vans[0]);
        }
    }
}
