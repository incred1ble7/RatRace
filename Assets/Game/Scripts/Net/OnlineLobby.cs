using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace MouseGame.Net
{
    public sealed class OnlineGame
    {
        public string Id;
        public string Name;
        public string Code;
        public int Players;
        public int MaxPlayers;
        public string MapKey;
        public bool Joinable;
    }

    public class OnlineLobby : MonoBehaviour
    {
        public static OnlineLobby Instance { get; private set; }

        const string KeyCode = "code";
        const string KeyPlayers = "players";
        const string KeyState = "state";
        const string KeyMap = "map";
        const string ConnectionType = "dtls";

        public readonly List<OnlineGame> Found = new List<OnlineGame>();
        public bool IsSearching { get; private set; }
        public string LastError { get; private set; }
        public string RoomCode { get; private set; }
        public event Action ListChanged;

        Lobby hosted;
        float nextHeartbeat;
        float nextPush;
        bool pushPending;
        string pushName;
        int pushPlayers;
        bool pushJoinable;
        string pushMap;

        UnityTransport Transport => NetworkManager.Singleton.GetComponent<UnityTransport>();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnApplicationQuit() => CloseHostedLobby();

        public async Task<bool> SignIn()
        {
            try
            {
                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                    await UnityServices.InitializeAsync();
                while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                LastError = null;
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogWarning("[Online] sign in failed: " + e);
                return false;
            }
        }

        public async Task<bool> Host(string lobbyName)
        {
            if (!await SignIn()) return false;
            try
            {
                var alloc = await RelayService.Instance.CreateAllocationAsync(GameConfig.MaxPlayers - 1);
                string code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                Transport.SetRelayServerData(AllocationUtils.ToRelayServerData(alloc, ConnectionType));
                RoomCode = code;

                var options = new CreateLobbyOptions
                {
                    IsPrivate = false,
                    Data = new Dictionary<string, DataObject>
                    {
                        [KeyCode] = new DataObject(DataObject.VisibilityOptions.Public, code),
                        [KeyPlayers] = new DataObject(DataObject.VisibilityOptions.Public, "1"),
                        [KeyState] = new DataObject(DataObject.VisibilityOptions.Public, "lobby"),
                        [KeyMap] = new DataObject(DataObject.VisibilityOptions.Public, GameConfig.Maps[0].NameKey),
                        ["ver"] = new DataObject(DataObject.VisibilityOptions.Public, Application.version, DataObject.IndexOptions.S1),
                    }
                };
                hosted = await LobbyService.Instance.CreateLobbyAsync(Clip(lobbyName, 30), GameConfig.MaxPlayers, options);
                nextHeartbeat = Time.unscaledTime + 15f;
                LastError = null;
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogWarning("[Online] host failed: " + e);
                CloseHostedLobby();
                return false;
            }
        }

        public async Task<bool> Join(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { LastError = "room_not_found"; return false; }
            if (!await SignIn()) return false;
            try
            {
                var join = await RelayService.Instance.JoinAllocationAsync(code);
                Transport.SetRelayServerData(AllocationUtils.ToRelayServerData(join, ConnectionType));
                RoomCode = code;
                LastError = null;
                return true;
            }
            catch (Exception e)
            {
                LastError = e is RelayServiceException ? "room_not_found" : e.Message;
                Debug.LogWarning("[Online] join failed: " + e);
                return false;
            }
        }

        public async void Search()
        {
            if (IsSearching) return;
            IsSearching = true;
            ListChanged?.Invoke();
            try
            {
                if (await SignIn())
                {
                    var options = new QueryLobbiesOptions
                    {
                        Count = 25,
                        Filters = new List<QueryFilter>
                        {
                            new QueryFilter(QueryFilter.FieldOptions.S1, Application.version, QueryFilter.OpOptions.EQ),
                        },
                        Order = new List<QueryOrder> { new QueryOrder(false, QueryOrder.FieldOptions.Created) },
                    };
                    var res = await LobbyService.Instance.QueryLobbiesAsync(options);
                    Found.Clear();
                    foreach (var l in res.Results)
                    {
                        if (l.Data == null || !l.Data.TryGetValue(KeyCode, out var c)) continue;
                        if (hosted != null && l.Id == hosted.Id) continue;
                        int players = l.Data.TryGetValue(KeyPlayers, out var p) && int.TryParse(p.Value, out var n) ? n : 1;
                        bool inLobby = !l.Data.TryGetValue(KeyState, out var s) || s.Value == "lobby";
                        Found.Add(new OnlineGame
                        {
                            Id = l.Id,
                            Name = l.Name,
                            Code = c.Value,
                            Players = players,
                            MaxPlayers = l.MaxPlayers,
                            MapKey = l.Data.TryGetValue(KeyMap, out var mp) ? mp.Value : "",
                            Joinable = inLobby && players < l.MaxPlayers,
                        });
                    }
                    LastError = null;
                }
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogWarning("[Online] search failed: " + e);
            }
            IsSearching = false;
            ListChanged?.Invoke();
        }

        public void UpdateHostInfo(string name, int players, bool joinable, string mapKey)
        {
            if (hosted == null) return;
            pushMap = mapKey;
            pushName = name;
            pushPlayers = players;
            pushJoinable = joinable;
            pushPending = true;
        }

        void Update()
        {
            if (hosted == null) return;
            if (Time.unscaledTime >= nextHeartbeat)
            {
                nextHeartbeat = Time.unscaledTime + 15f;
                Heartbeat(hosted.Id);
            }
            if (pushPending && Time.unscaledTime >= nextPush)
            {
                pushPending = false;
                nextPush = Time.unscaledTime + 2f;
                Push(hosted.Id);
            }
        }

        async void Heartbeat(string id)
        {
            try { await LobbyService.Instance.SendHeartbeatPingAsync(id); }
            catch (Exception e) { Debug.LogWarning("[Online] heartbeat failed: " + e.Message); }
        }

        async void Push(string id)
        {
            try
            {
                var options = new UpdateLobbyOptions
                {
                    Name = Clip(pushName, 30),
                    IsLocked = !pushJoinable,
                    Data = new Dictionary<string, DataObject>
                    {
                        [KeyPlayers] = new DataObject(DataObject.VisibilityOptions.Public, pushPlayers.ToString()),
                        [KeyState] = new DataObject(DataObject.VisibilityOptions.Public, pushJoinable ? "lobby" : "busy"),
                        [KeyMap] = new DataObject(DataObject.VisibilityOptions.Public, pushMap ?? ""),
                    }
                };
                var updated = await LobbyService.Instance.UpdateLobbyAsync(id, options);
                if (hosted != null && hosted.Id == id) hosted = updated;
            }
            catch (Exception e) { Debug.LogWarning("[Online] lobby update failed: " + e.Message); }
        }

        public void CloseHostedLobby()
        {
            RoomCode = null;
            if (hosted == null) return;
            string id = hosted.Id;
            hosted = null;
            pushPending = false;
            Delete(id);
        }

        async void Delete(string id)
        {
            try { await LobbyService.Instance.DeleteLobbyAsync(id); }
            catch (Exception e) { Debug.LogWarning("[Online] lobby delete failed: " + e.Message); }
        }

        static string Clip(string s, int max)
        {
            s = string.IsNullOrWhiteSpace(s) ? "RatRace game" : s.Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }
    }
}
