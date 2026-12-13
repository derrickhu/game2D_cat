using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 角色展示壳：
    /// - 3D 模式统一路由至全局唯一 HeroStageSingleton（Home / DressUp / Showcase 共用 1 份 1024² RT，VRAM 直降 60%+）；
    /// - 若 3D 资产缺失则自动优雅回退 2D 分层立绘；
    /// - 宿主销毁（如关闭穿搭大片弹窗）时自动安全剥离共享舞台，绝不误毁全局人偶。
    /// </summary>
    public class PaperDoll : MonoBehaviour
    {
        [SerializeField] Image wings;
        [SerializeField] Image hairBack;
        [SerializeField] Image body;
        [SerializeField] Image head;
        [SerializeField] WingMotes motes;

        /// <summary>启用真 3D Q 版黏土人舞台；缺少 3D 资产时自动回退 2D。</summary>
        public static bool Use3D = true;

        ScreenId ownerScreen = ScreenId.Home;
        bool alignToWorldPlinth = true;
        ItemDef lastDress;
        ItemDef lastWing;
        ItemDef lastHair;

        const float WingRootFromTop = 0.36f;
        const float WingWidthOverSlot = 1.18f;
        const float CanonH = 1084f;

        public static PaperDoll Create(Transform parent, Vector2 anchor, Vector2 offset, Vector2 size,
            ScreenId screen = ScreenId.DressUp, bool alignToPlinth = false)
        {
            RectTransform root = UiKit.Rect(parent, "PaperDoll", anchor, offset, size);
            var doll = root.gameObject.AddComponent<PaperDoll>();
            doll.ownerScreen = screen;
            doll.alignToWorldPlinth = alignToPlinth;
            doll.BuildLayers(size);
            return doll;
        }

        public static PaperDoll CreateFill(RectTransform parent, ScreenId screen = ScreenId.Home,
            bool alignToPlinth = true)
        {
            RectTransform root = UiKit.Stretch(parent, "PaperDoll");
            var doll = root.gameObject.AddComponent<PaperDoll>();
            doll.ownerScreen = screen;
            doll.alignToWorldPlinth = alignToPlinth;
            Vector2 size = parent.rect.size;
            if (size.x < 8f)
                size = new Vector2(640f, 804f);
            doll.BuildLayers(size);
            StretchLayers(root);
            return doll;
        }

        void BuildLayers(Vector2 size)
        {
            wings = UiKit.Icon(transform, "Wings", null, new Vector2(0.5f, 1f),
                new Vector2(0f, -size.y * WingRootFromTop), new Vector2(size.x * WingWidthOverSlot, size.y * 0.8f));
            hairBack = UiKit.Icon(transform, "HairBack", null, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            body = UiKit.Icon(transform, "Body", null, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            head = UiKit.Icon(transform, "Head", null, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            RectTransform moteHost = UiKit.Stretch(transform, "WingMotes");
            motes = moteHost.gameObject.AddComponent<WingMotes>();

            if (Use3D && PaperDoll3DStage.CanCreate())
            {
                if (wings != null) wings.enabled = false;
                if (hairBack != null) hairBack.enabled = false;
                if (body != null) body.enabled = false;
                if (head != null) head.enabled = false;
            }
        }

        static void StretchLayers(RectTransform root)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var child = (RectTransform)root.GetChild(i);
                if (child.gameObject.name == "Wings")
                    continue;
                child.anchorMin = Vector2.zero;
                child.anchorMax = Vector2.one;
                child.offsetMin = Vector2.zero;
                child.offsetMax = Vector2.zero;
            }
        }

        public void Show(ItemDef dress, ItemDef wingItem, ItemDef hair)
        {
            lastDress = dress;
            lastWing = wingItem;
            lastHair = hair;

            if (Use3D && PaperDoll3DStage.CanCreate())
            {
                HeroStageSingleton hero = HeroStageSingleton.Ensure();
                PaperDoll3DStage stage = hero.AttachHost((RectTransform)transform, ownerScreen, alignToWorldPlinth);
                if (stage != null && stage.IsReady)
                {
                    hero.ShowOutfit(dress, wingItem, hair);
                    if (wings != null) wings.enabled = false;
                    if (hairBack != null) hairBack.enabled = false;
                    if (body != null) body.enabled = false;
                    if (head != null) head.enabled = false;
                    if (motes != null)
                    {
                        var parent = (RectTransform)transform;
                        float slotH = parent.rect.height > 8f ? parent.rect.height : 778f;
                        motes.SetArea(new Vector2(0f, slotH * 0.08f), slotH * 0.72f, slotH * 0.45f);
                        motes.Play(wingItem);
                        motes.transform.SetAsLastSibling();
                    }
                    return;
                }
            }

            bool headless = dress != null && dress.layeredWithHair;
            LayoutWings(wingItem);
            ShowArt(hairBack, hair != null ? hair.wornBack : null);
            ShowArt(body, dress != null ? dress.worn : null);
            ShowArt(head, headless && hair != null ? hair.worn : null);

            int order = 0;
            if (wings != null) wings.transform.SetSiblingIndex(order++);
            if (hairBack != null) hairBack.transform.SetSiblingIndex(order++);
            if (body != null) body.transform.SetSiblingIndex(order++);
            if (head != null) head.transform.SetSiblingIndex(order++);
            if (motes != null)
            {
                motes.Play(wingItem);
                motes.transform.SetAsLastSibling();
            }
        }

        static float RootInSprite(string id)
        {
            if (id == "wing_aqua") return 0.40f;
            if (id == "wing_rose") return 0.46f;
            if (id == "wing_wisteria") return 0.56f;
            if (id == "wing_sunflower") return 0.46f;
            if (id == "wing_sea") return 0.42f;
            if (id == "wing_sakura") return 0.47f;
            if (id == "wing_plum") return 0.52f;
            if (id == "wing_pearl") return 0.48f;
            if (id == "wing_moon") return 0.35f;
            if (id == "wing_mint") return 0.50f;
            if (id == "wing_lilac") return 0.52f;
            if (id == "wing_glacier") return 0.55f;
            if (id == "wing_cocoa") return 0.51f;
            return 0.50f;
        }

        void LayoutWings(ItemDef wingItem)
        {
            if (wings == null) return;
            wings.sprite = wingItem != null ? wingItem.worn : null;
            wings.enabled = wings.sprite != null;
            var parent = (RectTransform)transform;
            Canvas.ForceUpdateCanvases();
            float slotH = parent.rect.height;
            if (slotH < 8f)
                slotH = 778f;

            float aspect = 1.1f;
            if (wings.sprite != null)
            {
                Rect sp = wings.sprite.rect;
                aspect = sp.width / Mathf.Max(1f, sp.height);
            }

            float slotW = slotH * 864f / CanonH;
            float wingW = slotW * WingWidthOverSlot;
            float wingH = wingW / Mathf.Max(0.05f, aspect);
            float rootFrac = RootInSprite(wingItem != null ? wingItem.id : null);
            float centerFromTop = slotH * WingRootFromTop + (0.5f - rootFrac) * wingH;
            var wr = wings.rectTransform;
            wr.anchorMin = new Vector2(0.5f, 1f);
            wr.anchorMax = new Vector2(0.5f, 1f);
            wr.pivot = new Vector2(0.5f, 0.5f);
            wr.sizeDelta = new Vector2(wingW, wingH);
            wr.anchoredPosition = new Vector2(0f, -centerFromTop);

            if (motes != null)
            {
                float rootY = slotH * 0.5f - centerFromTop;
                motes.SetArea(new Vector2(0f, rootY), wingW, wingH);
            }
        }

        void ShowArt(Image image, Sprite sprite)
        {
            if (image == null) return;
            image.sprite = sprite;
            LayoutArt(image);
            string key = CdnPortraits.KeyFor(sprite);
            if (key == null) return;
            CdnAssets.Bind(image, key, () => LayoutArt(image));
        }

        void LayoutArt(Image image)
        {
            if (image == null) return;
            image.enabled = image.sprite != null;
            if (image.sprite == null) return;
            var parent = (RectTransform)transform;
            Canvas.ForceUpdateCanvases();
            float slotH = parent.rect.height;
            if (slotH < 8f)
                slotH = 778f;
            var sp = image.sprite.rect;
            float aspect = sp.width / Mathf.Max(1f, sp.height);
            const float DesignW = 864f;
            float drawW = slotH * DesignW / CanonH;
            float drawH = drawW / aspect;
            var rt = image.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(drawW, drawH);
            image.preserveAspect = true;
        }

        public void Pop(ItemSlot? slot = null)
        {
            if (Use3D && HeroStageSingleton.Instance != null && HeroStageSingleton.Instance.IsReady)
            {
                if (slot.HasValue) HeroStageSingleton.Instance.PlayFitting(slot.Value);
                else HeroStageSingleton.Instance.PlayTwirlAndSmile();
                return;
            }
            StopAllCoroutines();
            StartCoroutine(PopRoutine());
        }

        public void SetYaw3D(float deg)
        {
            if (HeroStageSingleton.Instance != null)
                HeroStageSingleton.Instance.SetYaw(deg);
        }

        public void RefreshMode()
        {
            Show(lastDress, lastWing, lastHair);
        }

        System.Collections.IEnumerator PopRoutine()
        {
            RectTransform rect = (RectTransform)transform;
            float t = 0f;
            const float duration = 0.22f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float scale = 1f + 0.07f * Mathf.Sin(k * Mathf.PI);
                rect.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }
            rect.localScale = Vector3.one;
        }

        void OnDestroy()
        {
            if (HeroStageSingleton.Instance != null)
                HeroStageSingleton.Instance.DetachIfOwner(transform);
        }
    }
}
