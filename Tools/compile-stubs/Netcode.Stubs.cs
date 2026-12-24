// Compile-only stand-ins for the parts of Netcode for GameObjects 3.2.1 this project uses,
// so Tools/check-compile.sh can type-check networking code without building NGO and its
// Entities/Burst/Collections dependencies. Signatures are copied from the NGO 3.2.1 source
// (Runtime/...); bodies are empty. Never shipped: Unity compiles against the real package.
// If check-compile fails here after an NGO upgrade, re-copy the signatures from the package.
#pragma warning disable 0067, 0649, 0414
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unity.Netcode
{
    public enum RpcDelivery { Reliable = 0, Unreliable }
    public enum RpcInvokePermission { Everyone = 0, Server, Owner }
    public enum SendTo { Owner, NotOwner, Server, NotServer, Me, NotMe, Everyone, ClientsAndHost, Authority, NotAuthority, SpecifiedInParams }

    [AttributeUsage(AttributeTargets.Method)]
    public class RpcAttribute : Attribute
    {
        public RpcDelivery Delivery = RpcDelivery.Reliable;
        public RpcInvokePermission InvokePermission;
        public bool DeferLocal;
        public bool AllowTargetOverride;
        public RpcAttribute(SendTo target) { }
    }

    public interface IReaderWriter { bool IsReader { get; } bool IsWriter { get; } }

    public struct FastBufferWriter { public struct ForPrimitives { } }

    public ref struct BufferSerializer<TReaderWriter> where TReaderWriter : IReaderWriter
    {
        public bool IsReader => false;
        public bool IsWriter => false;
        public void SerializeValue(ref byte value) { }
        public void SerializeValue(ref string s, bool oneByteChars = false) { }
        public void SerializeValue<T>(ref T value, FastBufferWriter.ForPrimitives unused = default) where T : unmanaged, IComparable, IConvertible, IComparable<T>, IEquatable<T> { }
        public void SerializeValue<T>(ref T[] value, FastBufferWriter.ForPrimitives unused = default) where T : unmanaged, IComparable, IConvertible, IComparable<T>, IEquatable<T> { }
    }

    public abstract class BaseRpcTarget { }
    public enum RpcTargetUse { Temp, Persistent }
    public class RpcTarget { public BaseRpcTarget Single(ulong clientId, RpcTargetUse use) => null; }
    public struct RpcSendParams { public BaseRpcTarget Target; }
    public struct RpcReceiveParams { public ulong SenderClientId; }
    public struct RpcParams
    {
        public RpcSendParams Send;
        public RpcReceiveParams Receive;
        public static implicit operator RpcParams(BaseRpcTarget target) => default;
    }

    public interface INetworkSerializable { void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter; }

    public enum NetworkVariableReadPermission { Everyone, Owner }
    public enum NetworkVariableWritePermission { Server, Owner }

    public abstract class NetworkVariableBase { }

    public class NetworkVariable<T> : NetworkVariableBase
    {
        public delegate void OnValueChangedDelegate(T previousValue, T newValue);
        public OnValueChangedDelegate OnValueChanged;
        public NetworkVariable(T value = default, NetworkVariableReadPermission readPerm = NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission writePerm = NetworkVariableWritePermission.Server) { }
        public virtual T Value { get => default; set { } }
    }

    public struct NetworkObjectReference : INetworkSerializable, IEquatable<NetworkObjectReference>
    {
        public NetworkObjectReference(NetworkObject networkObject) { }
        public NetworkObjectReference(GameObject gameObject) { }
        public bool TryGet(out NetworkObject networkObject, NetworkManager networkManager = null) { networkObject = null; return false; }
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter { }
        public bool Equals(NetworkObjectReference other) => true;
        public static implicit operator NetworkObject(NetworkObjectReference networkObjectRef) => null;
        public static implicit operator NetworkObjectReference(NetworkObject networkObject) => default;
        public static implicit operator GameObject(NetworkObjectReference networkObjectRef) => null;
        public static implicit operator NetworkObjectReference(GameObject gameObject) => default;
    }

    public sealed class NetworkObject : MonoBehaviour
    {
        public bool IsPlayerObject { get; internal set; }
        public uint PrefabIdHash => 0;
        public bool IsSpawned { get; internal set; }
        public ulong OwnerClientId { get; internal set; }
        public void Spawn(bool destroyWithScene = false) { }
        public void SpawnWithOwnership(ulong clientId, bool destroyWithScene = false) { }
        public void Despawn(bool destroy = true) { }
    }

    public abstract class NetworkBehaviour : MonoBehaviour
    {
        public NetworkManager NetworkManager => null;
        public bool IsOwner { get; internal set; }
        public bool IsServer { get; private set; }
        public bool IsClient { get; private set; }
        public bool IsHost { get; private set; }
        public bool IsSpawned { get; internal set; }
        public NetworkObject NetworkObject => null;
        public RpcTarget RpcTarget { get; private set; }
        public ulong OwnerClientId { get; internal set; }
        public virtual void OnNetworkSpawn() { }
        public virtual void OnNetworkDespawn() { }
    }

    public abstract class NetworkTransport : MonoBehaviour
    {
        public abstract ulong GetCurrentRtt(ulong clientId);
    }

    public class NetworkPrefabs { public bool Contains(GameObject prefab) => false; }

    [Serializable]
    public class NetworkConfig
    {
        public NetworkTransport NetworkTransport = null;
        public GameObject PlayerPrefab;
        public NetworkPrefabs Prefabs = new NetworkPrefabs();
        public uint TickRate = 30;
        public bool ConnectionApproval = false;
        public byte[] ConnectionData = new byte[0];
        public bool EnableSceneManagement = true;
    }

    public class NetworkManager : MonoBehaviour
    {
        public const ulong ServerClientId = 0;
        public static NetworkManager Singleton { get; private set; }
        public NetworkConfig NetworkConfig;
        public ulong LocalClientId => 0;
        public bool IsServer => false;
        public bool IsClient => false;
        public bool IsHost => false;
        public bool IsListening => false;
        public bool IsConnectedClient => false;
        public bool ShutdownInProgress => false;
        public string DisconnectReason => null;
        public IReadOnlyList<ulong> ConnectedClientsIds => null;

        public class ConnectionApprovalResponse
        {
            public bool Approved;
            public bool CreatePlayerObject;
            public uint? PlayerPrefabHash;
            public Vector3? Position;
            public Quaternion? Rotation;
            public bool Pending;
            public string Reason;
        }

        public struct ConnectionApprovalRequest
        {
            public byte[] Payload;
            public ulong ClientNetworkId;
        }

        public Action<ConnectionApprovalRequest, ConnectionApprovalResponse> ConnectionApprovalCallback { get => null; set { } }
        public event Action<ulong> OnClientConnectedCallback;
        public event Action<ulong> OnClientDisconnectCallback;
        public event Action OnServerStarted = null;
        public event Action<bool> OnClientStopped = null;

        public void AddNetworkPrefab(GameObject prefab) { }
        public bool StartServer() => false;
        public bool StartClient() => false;
        public bool StartHost() => false;
        public void DisconnectClient(ulong clientId, string reason = null) { }
        public void Shutdown(bool discardMessageQueue = false) { }
    }
}

namespace Unity.Netcode.Components
{
    public class NetworkTransform : NetworkBehaviour
    {
        public enum AuthorityModes { Server, Owner }
        public AuthorityModes AuthorityMode;
        public bool UseUnreliableDeltas = false;
        public bool SyncPositionX = true, SyncPositionY = true, SyncPositionZ = true;
        public bool SyncRotAngleX = true, SyncRotAngleY = true, SyncRotAngleZ = true;
        public bool SyncScaleX = true, SyncScaleY = true, SyncScaleZ = true;
        public bool InLocalSpace = false;
        public bool Interpolate = true;
        public void Teleport(Vector3 newPosition, Quaternion newRotation, Vector3 newScale) { }
    }

    public abstract class NetworkRigidbodyBase : NetworkBehaviour
    {
        public bool UseRigidBodyForMotion;
        public bool AutoUpdateKinematicState = true;
        public bool AutoSetKinematicOnDespawn = true;
    }

    public class NetworkRigidbody : NetworkRigidbodyBase { }
}

namespace Unity.Netcode.Transports.UTP
{
    public partial class UnityTransport : NetworkTransport
    {
        public override ulong GetCurrentRtt(ulong clientId) => 0;
        public void SetConnectionData(string ipv4Address, ushort port, string listenAddress = null) { }
        public void SetConnectionData(bool forceOverrideCommandLineArgs, string ipv4Address, ushort port, string listenAddress = null) { }
    }
}
