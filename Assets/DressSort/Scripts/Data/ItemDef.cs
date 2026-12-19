using UnityEngine;

namespace DressSort
{
    public enum ItemSlot
    {
        Dress,
        Wings,
        Hair,
        Shoes,
        Headwear,
    }

    /// <summary>一件可收集的装扮。</summary>
    [CreateAssetMenu(menuName = "一裙又一裙/物品", fileName = "Item")]
    public class ItemDef : ScriptableObject
    {
        public string id;
        public string displayName;
        public ItemSlot slot = ItemSlot.Dress;

        public Sprite ResolveIcon() => id == "mystery"
            ? Ui3DKits.GetSprite("berry_gift")
            : StudioCatalog.Index(id) >= 0 ? StudioArt.Get(StudioCatalog.Base(StudioCatalog.Index(id)))
            : WardrobeIcons.Find(GameDatabase.CanonicalId(id));

        [Tooltip("关掉之后这件只能在衣柜收藏，不会出现在棋盘上")]
        public bool boardEligible = true;

        [Tooltip("归类完成时列高亮用的颜色")]
        public Color accent = new Color(1f, 0.24f, 0.55f);

        public bool unlockedFromStart;
    }
}
