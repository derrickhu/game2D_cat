using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 工坊做成一件衣服后，就在本页弹出的庆祝。绣绷、针脚和彩珠，不走关卡结算那套礼盒红幕。
    /// </summary>
    public class CraftCelebrate : MonoBehaviour
    {

        const int Beads = 22;

        static readonly Color Cocoa = new Color(0.42f, 0.24f, 0.2f, 1f);
        static readonly Color Cream = new Color(1f, 0.96f, 0.88f, 1f);
        static readonly Color Mint = new Color(0.62f, 0.88f, 0.74f, 1f);
        static readonly Color[] BeadsColors =
        {
            new Color(0.62f, 0.88f, 0.74f),
            new Color(1f, 0.72f, 0.64f),
            new Color(0.93f, 0.45f, 0.58f),
            new Color(0.76f, 0.66f, 0.9f),
            new Color(1f, 0.86f, 0.45f),
            new Color(1f, 0.97f, 0.9f),
        };

        struct Bead
        {
            public RectTransform rect;
            public Image image;
            public Vector2 vel;
            public float life;
        }

        RectTransform hoop;
        RectTransform picture;
        readonly List<Vector2> origins = new List<Vector2>();
        readonly List<RectTransform> ingredients = new List<RectTransform>();
        CanvasGroup caption;
        CanvasGroup nameGroup;
        RectTransform wearRect;
        RectTransform keepRect;
        Button wearButton;
        Button keepButton;
        Image dim;
        Image shock;

        readonly List<Bead> beads = new List<Bead>();
        float age;
        bool popped;
        bool closed;

        public static CraftCelebrate Show(RectTransform parent, ItemDef item, GameDatabase db, Image[] stock,
            Action onWear, Action onKeep, ItemDef newPattern = null, bool newColor = false, bool firstDress = false)
        {
            var go = new GameObject("CraftCelebrate", typeof(RectTransform), typeof(CraftCelebrate));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();
            var view = go.GetComponent<CraftCelebrate>();
            view.Build(item, db, stock, onWear, onKeep, newPattern, newColor, firstDress);
            if (firstDress) FirstOutfitGuide.Create(rect).Point(view.wearRect);
            return view;
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            if (popped) Sfx.FadeCelebration();
            Destroy(gameObject);
        }

        void Build(ItemDef item, GameDatabase db, Image[] stock, Action onWear, Action onKeep, ItemDef newPattern, bool newColor, bool firstDress)
        {
            Image shade = UiKit.Icon(transform, "Dim", UiKit.SoftRect, Vector2.zero, Vector2.zero, Vector2.one * 4f);
            var shadeRect = shade.rectTransform;
            shadeRect.anchorMin = Vector2.zero;
            shadeRect.anchorMax = Vector2.one;
            shadeRect.offsetMin = Vector2.zero;
            shadeRect.offsetMax = Vector2.zero;
            shade.type = Image.Type.Sliced;
            shade.color = new Color(0.09f, 0.16f, 0.40f, 0f);
            shade.raycastTarget = true;
            dim = shade;

            RectTransform stage = UiKit.Rect(transform, "Stage", new Vector2(0.5f, 0.58f), Vector2.zero, Vector2.zero);

            hoop = UiKit.Rect(stage, "Hoop", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Sprite frameSprite = Ui3DKits.GetSprite("loom_hoop") ?? HoopSprite();
            if (frameSprite != null)
            {
                float frameW = 720f;
                float frameH = frameW * frameSprite.rect.height / Mathf.Max(1f, frameSprite.rect.width);
                UiKit.Icon(hoop, "Frame", frameSprite, new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(frameW, frameH));
            }
            else
            {
                Disc(hoop, "Rim", 740f, Cocoa);
                Disc(hoop, "Cloth", 676f, Cream);
                Disc(hoop, "Wash", 620f, new Color(Mint.r, Mint.g, Mint.b, 0.95f));
            }
            shock = Disc(hoop, "Shock", 680f, new Color(1f, 0.98f, 0.93f, 0f));
            shock.transform.SetAsFirstSibling();

            Vector2 pictureSize = item.slot == ItemSlot.Dress ? new Vector2(459f, 490f) : new Vector2(420f, 420f);
            Image icon = UiKit.Icon(hoop, "Picture", null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -24f), pictureSize);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            WardrobeStyleCatalog.BindItemIconZeroFlash(icon, item);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -6f), Ui3DKits.CocoaShadow);
            picture = icon.rectTransform;
            picture.localScale = Vector3.zero;
            hoop.localScale = Vector3.zero;

            Ui3DKits.FitBoardToSafeArea(stage, new Vector2(920f, 1340f), 40f);
            int[] recipe = CraftCatalog.RecipeOf(item.id);
            if (recipe != null)
                for (int m = 0; m < recipe.Length; m++)
                {
                    if (recipe[m] <= 0) continue;
                    var mat = UiKit.Icon(stage, "Ingredient", CraftView.MatIcon(db, m),
                        new Vector2(.5f,.5f), Vector2.zero, Vector2.one * 148);
                    mat.raycastTarget = false;
                    mat.rectTransform.localScale = Vector3.zero;
                    ingredients.Add(mat.rectTransform);
                    origins.Add(stock[m] != null ? (Vector2)stage.InverseTransformPoint(stock[m].transform.position)
                        : new Vector2(0, -600));
                }

            var words = new GameObject("Words", typeof(RectTransform), typeof(CanvasGroup));
            words.transform.SetParent(stage, false);
            var wordRect = (RectTransform)words.transform;
            wordRect.anchorMin = new Vector2(0.5f, 0.5f);
            wordRect.anchorMax = new Vector2(0.5f, 0.5f);
            wordRect.sizeDelta = Vector2.zero;
            caption = words.GetComponent<CanvasGroup>();
            caption.alpha = 0f;
            string headline = item.slot == ItemSlot.Hair ? (newColor ? "新发色做好啦" : "新发型做好啦") : "做好啦";
            Text title = Ui3DKits.MakeText(wordRect, "Title", headline, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 496f), new Vector2(640f, 88f), 62, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(title, Ui3DKits.StrokeBerry, 3.4f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xEC, 0xB8, 0xFF),
                bottomLip: 1.18f, shadowAlpha: 0.30f);

            Text kind = Ui3DKits.MakeText(wordRect, "Kind", firstDress ? item.displayName : KindOf(item), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 418f), new Vector2(640f, 48f), Ui3DKits.T2, Ui3DKits.Gold,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(kind, Ui3DKits.StrokeAmber, 2.3f,
                useGradient: true, topColor: new Color32(0xFF, 0xFA, 0xD6, 0xFF), bottomColor: new Color32(0xFF, 0xB8, 0x30, 0xFF),
                bottomLip: 1.05f, shadowAlpha: 0.24f);

            string message = newPattern == null ? "已放入衣柜" : "解锁「" + WardrobeStyleCatalog.ItemName(newPattern) + "」图纸";
            Text name = Ui3DKits.MakeText(stage, "Name", message, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -438f), new Vector2(760f, 64f), 44, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(name, Ui3DKits.StrokeCocoa, 2.8f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xEB, 0xF3, 0xFF, 0xFF),
                bottomLip: 1.12f, shadowAlpha: 0.26f);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 30;
            name.resizeTextMaxSize = 44;
            nameGroup = name.gameObject.AddComponent<CanvasGroup>();
            nameGroup.alpha = 0f;
            if (newPattern != null)
            {
                name.rectTransform.anchoredPosition += Vector2.right * 46;
                var paper=UiKit.Icon(name.transform,"NextBlueprint",null,Vector2.one*.5f,
                    new Vector2(-Mathf.Min(380,name.preferredWidth*.5f)-51,0),Vector2.one*88);
                StudioArt.Pattern(paper,newPattern);
            }

            wearButton = Ui3DKits.MakeJellyButton(stage, "WearButton", "lobby_lime", firstDress ? "去装扮试穿" : "现在换上",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -552f), new Vector2(520f, 104f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.93f,
                onClick: () => onWear?.Invoke());
            Ui3DKits.AddSoftShadow(wearButton.targetGraphic, new Vector2(0f, -6f));
            wearRect = (RectTransform)wearButton.transform;
            wearRect.localScale = Vector3.zero;
            wearButton.interactable = false;
            KeepColor(wearButton);

            keepButton = Ui3DKits.MakeJellyButton(stage, "KeepButton", "lobby_blue", firstDress ? "暂不试穿" : "先放衣柜",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -672f), new Vector2(400f, 86f),
                Ui3DKits.T2, Ui3DKits.CreamLight, outlineText: true, pressedScale: 0.93f);
            Sfx.BindSilent(keepButton, () =>
            {
                Sfx.Play(SfxId.HangerClip);
                onKeep?.Invoke();
            });
            Ui3DKits.AddSoftShadow(keepButton.targetGraphic, new Vector2(0f, -5f));
            keepRect = (RectTransform)keepButton.transform;
            keepRect.localScale = Vector3.zero;
            keepButton.interactable = false;
            KeepColor(keepButton);

        }

        void Update()
        {
            if (closed) return;
            float dt = Time.deltaTime;
            float previous = age;
            age += dt;
            // Tie the snip to the first ingredient landing. If a hitch skips
            // straight to the reveal, leave that downbeat to the finished piece.
            if (previous < .48f && age >= .48f && age < .56f)
                Sfx.Play(SfxId.Craft);

            float shade = Smooth(age / 0.22f);
            dim.color = new Color(0.09f, 0.16f, 0.40f, shade * 0.72f);

            float hoopK = OutBack(Mathf.Clamp01(age / 0.46f));
            hoop.localScale = Vector3.one * hoopK;

            float picK = OutBack(Mathf.Clamp01((age - 0.54f) / 0.36f));
            picture.localScale = Vector3.one * picK;
            float breathe = age > .9f ? 1f + Mathf.Sin((age - .9f) * 2.4f) * 0.028f : 1f;
            picture.localScale *= breathe;
            picture.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-10f, 0f, picK));

            float wave = Mathf.Clamp01((age - 0.52f) / 0.55f);
            shock.color = new Color(1f, 0.98f, 0.93f, Mathf.Sin(Mathf.PI * wave) * .42f);
            shock.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.35f, wave);

            if (ingredients.Count > 0)
            {
                for (int i = 0; i < ingredients.Count; i++)
                {
                    float order = i / Mathf.Max(1f, ingredients.Count - 1);
                    float t = Mathf.Clamp01((age - .12f * order) / .48f);
                    float k = Smooth(t);
                    float side = order * 2 - 1;
                    float arc = 4 * k * (1 - k);
                    var mat = ingredients[i];
                    mat.anchoredPosition = origins[i] * (1 - k) + new Vector2(side * 151, 210) * arc;
                    mat.localScale = Vector3.one * (.42f + .68f * arc) * Smooth(Mathf.Clamp01(t * 9))
                        * (1 - Smooth(Mathf.Clamp01((t - .72f) / .28f)));
                    mat.localRotation = Quaternion.Euler(0, 0, side * 26 * arc);
                }
            }

            if (age >= .6f) ingredients.Clear();
            if (caption != null)
                caption.alpha = Smooth(Mathf.Clamp01((age - 0.48f) / 0.28f));
            if (nameGroup != null)
                nameGroup.alpha = Smooth(Mathf.Clamp01((age - 0.61f) / 0.28f));

            float wearK = OutBack(Mathf.Clamp01((age - 0.72f) / 0.34f));
            float keepK = OutBack(Mathf.Clamp01((age - 0.79f) / 0.34f));
            wearRect.localScale = Vector3.one * wearK;
            keepRect.localScale = Vector3.one * keepK;
            if (age > 0.95f)
            {
                wearButton.interactable = true;
                keepButton.interactable = true;
            }

            if (!popped && age >= 0.59f)
            {
                popped = true;
                Sfx.Play(SfxId.Reveal);
                WxBridge.Vibrate(WxBridge.Buzz.Medium);
                Burst();
            }
            StepBeads(dt);
        }

        void Burst()
        {
            var spark = Ui3DKits.GetSprite("stage_spark");
            for (int i = 0; i < Beads; i++)
            {
                Color ink = BeadsColors[i % BeadsColors.Length];
                float size = UnityEngine.Random.Range(28f, 58f);
                Image dot = UiKit.Icon(hoop, "Bead", spark != null ? spark : UiKit.Circle, new Vector2(0.5f, 0.5f),
                    UnityEngine.Random.insideUnitCircle * 40f, Vector2.one * size);
                dot.color = ink;
                dot.raycastTarget = false;
                dot.transform.SetSiblingIndex(picture.GetSiblingIndex());
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float speed = UnityEngine.Random.Range(420f, 980f);
                beads.Add(new Bead
                {
                    rect = dot.rectTransform,
                    image = dot,
                    vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed + new Vector2(0f, 280f),
                    life = UnityEngine.Random.Range(0.7f, 1.15f),
                });
            }
        }

        void StepBeads(float dt)
        {
            for (int i = beads.Count - 1; i >= 0; i--)
            {
                Bead bead = beads[i];
                if (bead.rect == null) { beads.RemoveAt(i); continue; }
                bead.life -= dt;
                bead.vel.y -= 1600f * dt;
                bead.rect.anchoredPosition += bead.vel * dt;
                float a = Mathf.Clamp01(bead.life / 0.35f);
                Color c = bead.image.color;
                c.a = a;
                bead.image.color = c;
                beads[i] = bead;
                if (bead.life <= 0f)
                {
                    Destroy(bead.rect.gameObject);
                    beads.RemoveAt(i);
                }
            }
        }

        static Sprite HoopSprite()
        {
            Sprite sprite = Resources.Load<Sprite>("Ui/craft_hoop");
#if UNITY_EDITOR
            if (sprite == null)
                sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/DressSort/Art/Ui/Workshop/craft_hoop.png");
#endif
            return sprite;
        }

        static string KindOf(ItemDef item)
        {
            if (item.slot == ItemSlot.Hair) return WardrobeStyleCatalog.ItemName(item);
            if (item.slot == ItemSlot.Shoes) return "新鞋子";
            if (item.slot == ItemSlot.Wings) return "新翅膀";
            return "新裙子";
        }

        static Image Disc(Transform parent, string name, float size, Color color)
        {
            Image image = UiKit.Icon(parent, name, UiKit.Circle, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(size, size));
            image.color = color;
            return image;
        }

        static Button Pill(Transform parent, string caption, Vector2 offset, Vector2 size, Sprite sprite,
            Color ink, int fontSize, Action onClick)
        {
            Button button = UiKit.Button(parent, caption, new Vector2(0.5f, 0.5f), offset, size,
                sprite, ink, fontSize, () => onClick?.Invoke());
            UiKit.FitPill(button.targetGraphic as Image, sprite, size.y);
            return button;
        }

        static void KeepColor(Button button)
        {
            ColorBlock colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }
    }
}
