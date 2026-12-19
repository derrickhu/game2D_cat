using UnityEngine;

namespace DressSort
{
    /// <summary>首页、试衣和拍照共用一个 3D 舞台，各自提供布局锚点和背饰特效。</summary>
    public class PaperDoll : MonoBehaviour
    {
        WingMotes motes;
        ScreenId ownerScreen;
        bool alignToWorldPlinth;

        // 舞台由多个页面共享，轻点反应跟随当前宿主。
        internal System.Action TapAction { get; set; }

        public static PaperDoll Create(Transform parent, Vector2 anchor, Vector2 offset, Vector2 size,
            ScreenId screen = ScreenId.DressUp, bool alignToPlinth = false) =>
            Attach(UiKit.Rect(parent, "PaperDoll", anchor, offset, size), screen, alignToPlinth);

        public static PaperDoll CreateFill(RectTransform parent, ScreenId screen = ScreenId.Home,
            bool alignToPlinth = true) =>
            Attach(UiKit.Stretch(parent, "PaperDoll"), screen, alignToPlinth);

        static PaperDoll Attach(RectTransform root, ScreenId screen, bool alignToPlinth)
        {
            var doll = root.gameObject.AddComponent<PaperDoll>();
            doll.ownerScreen = screen;
            doll.alignToWorldPlinth = alignToPlinth;
            doll.motes = UiKit.Stretch(root, "WingMotes").gameObject.AddComponent<WingMotes>();
            return doll;
        }

        public void Show(ItemDef dress, ItemDef wingItem, ItemDef hair, ItemDef shoes=null)
        {
            var hero = HeroStageSingleton.Ensure();
            var parent = (RectTransform)transform;
            var stage = hero.AttachHost(parent, ownerScreen, alignToWorldPlinth);
            if (stage == null || !stage.IsReady)
            {
                Debug.LogError("[PaperDoll] 3D 人物舞台未就绪");
                return;
            }
            hero.ShowOutfit(dress, wingItem, hair, shoes);
            float height = parent.rect.height > 8f ? parent.rect.height : 778f;
            motes.SetArea(new Vector2(0f, height * .08f), height * .72f, height * .45f);
            motes.Play(wingItem);
            motes.transform.SetAsLastSibling();
        }

        public void Pop(ItemSlot? slot = null)
        {
            var hero = HeroStageSingleton.Instance;
            if (hero == null || !hero.IsReady) return;
            if (slot.HasValue) hero.PlayFitting(slot.Value);
            else hero.PlayTwirlAndSmile();
        }

        public void SetYaw3D(float deg)
        {
            if (HeroStageSingleton.Instance != null)
                HeroStageSingleton.Instance.SetYaw(deg);
        }

        void OnDestroy()
        {
            if (HeroStageSingleton.Instance != null)
                HeroStageSingleton.Instance.DetachIfOwner(transform);
        }
    }
}
