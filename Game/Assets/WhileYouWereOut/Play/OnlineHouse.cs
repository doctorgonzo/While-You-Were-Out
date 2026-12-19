using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your house on the server, and the street it's on. Changes are sent as you make them. Anything the
    /// server hasn't got yet is also kept on this computer, so losing the connection can't lose work.
    /// </summary>
    public sealed class OnlineHouse : IDisposable
    {
        /// <summary>Somebody else's lot: their house as it looks from outside, or an empty lot if they haven't proved one.</summary>
        public sealed class Neighbor
        {
            public int Lot;
            public string Name;
            public bool CanRob;
            public HouseLayout House;
        }

        public sealed class StreetPlan
        {
            public int MyLot;
            public readonly List<Neighbor> Neighbors = new List<Neighbor>();
        }

        readonly Online _online;
        readonly string _unsentPath;
        readonly CancellationTokenSource _closing = new CancellationTokenSource();
        string _unsent;
        bool _hurry;
        Task _sending = Task.CompletedTask;

        public HouseLayout House { get; private set; }

        /// <summary>Why the latest changes aren't on the server, or null if all is well.</summary>
        public string Trouble { get; private set; }
        public bool Saving => _unsent != null || !_sending.IsCompleted;

        /// <summary>How far ahead the server's clock is.</summary>
        public TimeSpan Ahead { get; private set; }

        public OnlineHouse(Online online)
        {
            _online = online;
            _unsentPath = Path.Combine(Application.persistentDataPath, $"unsent-{online.Id}.txt");
        }

        public void Dispose()
        {
            _closing.Cancel();
            _online.Dispose();
        }

        /// <summary>Gets your house. The first time, the one you've been building offline moves in.</summary>
        public async Task Load()
        {
            if (File.Exists(_unsentPath))
            {
                try
                {
                    Save(HouseFile.Read(File.ReadAllText(_unsentPath)));
                    return;
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IOException)
                {
                    Debug.LogWarning("Couldn't read the changes that weren't sent: " + e.Message);
                    File.Copy(_unsentPath, _unsentPath + ".broken", true);
                    File.Delete(_unsentPath);
                }
            }
            string text = JsonUtility.FromJson<HouseText>(await _online.Ask(HttpMethod.Get, "/house")).house;
            if (string.IsNullOrEmpty(text)) Save(Builder.Current());
            else House = HouseFile.Read(text);
        }

        public void Save(HouseLayout house)
        {
            House = house;
            _unsent = HouseFile.Write(house);
            File.WriteAllText(_unsentPath, _unsent);
            if (_sending.IsCompleted) _sending = Send();
        }

        async Task Send()
        {
            while (_unsent != null && !_closing.IsCancellationRequested)
            {
                try
                {
                    // Waits a moment, so a burst of changes goes as one.
                    for (int i = 0; i < 10 && !_hurry; i++) await Task.Delay(100, _closing.Token);
                    string text = _unsent;
                    _unsent = null;
                    try
                    {
                        await _online.Ask(HttpMethod.Put, "/house", JsonUtility.ToJson(new HouseText { house = text }));
                        Trouble = null;
                        if (_unsent == null) File.Delete(_unsentPath);
                    }
                    catch (Online.Refused e)
                    {
                        Trouble = e.Message; // the same house would only be refused again, so wait for a change
                    }
                    catch (Exception e) when (Online.Unreachable(e))
                    {
                        _unsent ??= text;
                        Trouble = "Can't reach the server. Your changes are safe here, and will be sent when it's back.";
                        _hurry = false;
                        await Task.Delay(4000, _closing.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    return; // the game is closing, and the changes are on disk
                }
            }
        }

        /// <summary>Sends whatever's waiting, and gives up if the server can't be reached.</summary>
        async Task Flush()
        {
            _hurry = true;
            try
            {
                while (Saving && Trouble == null) await Task.Delay(30, _closing.Token);
            }
            finally
            {
                _hurry = false;
            }
        }

        /// <summary>Who lives where, as of now. Loads your own house first if it hasn't been.</summary>
        public async Task<StreetPlan> FindStreet()
        {
            if (House == null) await Load();
            await Flush();
            var found = JsonUtility.FromJson<StreetText>(await _online.Ask(HttpMethod.Get, "/street"));
            Ahead = DateTimeOffset.FromUnixTimeMilliseconds(found.time) - DateTimeOffset.UtcNow;
            var plan = new StreetPlan();
            foreach (var lot in found.lots)
            {
                if (lot.mine) plan.MyLot = lot.lot;
                else
                {
                    bool built = !string.IsNullOrEmpty(lot.house);
                    plan.Neighbors.Add(new Neighbor { Lot = lot.lot, Name = lot.name, CanRob = built, House = built ? HouseFile.Read(lot.house) : new HouseLayout() });
                }
            }
            return plan;
        }

        /// <summary>The whole of somebody's house, to rob it.</summary>
        public async Task<HouseLayout> Rob(int lot) =>
            HouseFile.Read(JsonUtility.FromJson<HouseText>(await _online.Ask(HttpMethod.Post, $"/street/{lot}/rob")).house);

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] sealed class HouseText { public string house; }
        [Serializable] sealed class LotText { public int lot; public string name, house; public bool mine; }
        [Serializable] sealed class StreetText { public long time; public LotText[] lots; }
#pragma warning restore 0649
    }
}
