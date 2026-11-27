using UnityEngine;
using UnityEngine.EventSystems;

namespace DressSort
{
    /// <summary>按下缩一点、松手弹回来。挂在任意按钮上。</summary>
    public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float pressed = 0.9f;
        float rest = 1f;
        float target = 1f;
        float current = 1f;
        float velocity;
        bool down;

        /// <summary>松手后回到的大小，选中态的按钮会比 1 大一点。</summary>
        public float Rest
        {
            get => rest;
            set
            {
                rest = value;
                if (!down) target = rest;
            }
        }

        public static void Attach(Component host, float pressed = 0.9f)
        {
            if (host == null || !Application.isPlaying) return;
            var press = host.GetComponent<PressScale>();
            if (press == null) press = host.gameObject.AddComponent<PressScale>();
            press.pressed = pressed;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            down = true;
            target = rest * pressed;
        }

        public void OnPointerUp(PointerEventData eventData) => Lift();
        public void OnPointerExit(PointerEventData eventData) => Lift();

        void Lift()
        {
            down = false;
            target = rest;
        }

        void Update()
        {
            if (Mathf.Abs(current - target) < 0.0005f && Mathf.Abs(velocity) < 0.0005f) return;
            // 欠阻尼弹簧，松手时会冲过 1 一点再回来
            float force = (target - current) * 520f - velocity * 22f;
            velocity += force * Time.unscaledDeltaTime;
            current += velocity * Time.unscaledDeltaTime;
            transform.localScale = Vector3.one * current;
        }

        void OnDisable()
        {
            down = false;
            target = current = rest;
            velocity = 0f;
            transform.localScale = Vector3.one * rest;
        }
    }
}
