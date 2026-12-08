using System;
using TMPro;
using UnityEngine;

[CreateAssetMenu(menuName="CCU/第一關設定")]
public class DeliveryLevelConfig : ScriptableObject
{
    [Serializable] public class Shop
    {
        public string displayName;
        public string sourceObjectPath;
        public Vector3 pickupPoint;
        public Vector3 storefrontPoint;
        public Vector3 counterPoint;
        public Vector3 counterForward;
        public float radius = 5;
    }
    public float timeLimit = 60;
    public float stopSpeedKmh = 8;
    public float pickupSeconds = 1.2f;
    public Shop[] shops = Array.Empty<Shop>();
    public TMP_FontAsset font;
    public Sprite markerSprite;
    public Material markerMaterial;
    public Material impactMaterial;
    public GameObject shopkeeperPrefab;
    [Header("第一關市區取餐車流（只在執行時套用）")]
    public int vehicles = 130;
    public int pedestrians = 80;
    public float carMaxKmh = 42;
    public float scooterMaxKmh = 45;
    [Range(0,1)] public float scooterShare = .6f;
    [Range(0,1)] public float bicycleShare = .2f;
}
