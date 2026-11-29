using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

namespace Stunt.EditorTools
{
    /// <summary>Мережа в сцені: NetworkManager з транспортом Unity і шаблоном гравця (NetRider).</summary>
    public static class NetworkSetup
    {
        const string PrefabPath = "Assets/Prefabs/NetRider.prefab";

        public static void AddToScene()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
                var tmp = new GameObject("NetRider");
                tmp.AddComponent<NetworkObject>();
                tmp.AddComponent<NetRider>();
                prefab = PrefabUtility.SaveAsPrefabAsset(tmp, PrefabPath);
                Object.DestroyImmediate(tmp);
            }

            var go = new GameObject("NetworkManager");
            var nm = go.AddComponent<NetworkManager>();
            var transport = go.AddComponent<UnityTransport>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                PlayerPrefab = prefab,
                TickRate = 30,
            };
            nm.RunInBackground = true;
        }
    }
}
