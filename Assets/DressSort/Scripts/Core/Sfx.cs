#if !DOUYIN_MINIGAME && (UNITY_MINIGAME || WEIXINMINIGAME || UNITY_WEIXINMINIGAME || MINIGAME_SUBPLATFORM_WEIXIN)
#define DRESS_WX
#endif
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    public enum SfxId
    {
        Tap,
        Deny,
        Lift,
        Place,
        Clear,
        Unlock,
        Cover,
        Alarm,
        AlarmOff,
        Undo,
        Shuffle,
        Swap,
        Win,
        GiftLand,
        GiftPop,
        Claim,
        Craft,
        Equip,
        Popup,
        Pack,
        Heart,
        Stuck,
        Whoosh,
        Land,
        Drop,
        Clear2,
        Clear3,
        Clear4,
        Finale,
        Confetti,
        DealIn,
        StepsWarn,
        HardLevel,
        Gate,
        Hop,
        Seat,
        CarDepart,
        CarArrive,
        StageReward,
        HangerClip,
        HandCatch,
        Fold1,
        Fold2,
        Fold3,
        Fold4,
        FabricLift,
        Rail,
        Silk,
        Pin,
        Feather,
        Sew,
        Reveal,
        Dye,
        TakeOff,
        SaveLook,
        Kitten,
        BoardMove1, BoardMove2, BoardMove3, BoardMove4,
        BoardFinish1, BoardFinish2, BoardFinish3, BoardFinish4,
        PackStuck,
    }

    public enum BgmId
    {
        None,
        Lobby,
        Play,
        Event,
    }

    /// <summary>
    /// 短音效在 Resources/Audio，按下即播。
    /// 背景音乐在云存储，清单是 CdnManifest。编辑器读 CdnArt，微信用播放器缓存后再循环。
    /// 音色是一套的：棉花、绸带、小银铃、八音盒。
    /// </summary>
    public static class Sfx
    {
        // 编辑器里由 CdnAudioHook 填上。微信包不走这里。
        public static Func<string, AudioClip> EditorMusic;
        const string Folder = "Audio/";

        static readonly string[] Files =
        {
            "ui_tap", "ui_deny", "cloth_lift", "cloth_place", "column_clear",
            "lock_open", "cover_slide", "alarm", "alarm_off", "undo",
            "shuffle", "swap", "win", "gift_land", "gift_pop",
            "claim", "craft", "equip", "popup", "pack", "heart", "stuck",
            "dress_whoosh", "dress_land", "dress_drop", "column_clear_2", "column_clear_3", "column_clear_4",
            "level_finale", "confetti_pop", "deal_in", "steps_warn", "hard_level",
            "pack_gate", "pack_hop", "pack_seat", "car_depart", "car_arrive", "pack_reward",
            "wardrobe_clip", "wardrobe_catch", "wardrobe_fold1", "wardrobe_fold2", "wardrobe_fold3", "wardrobe_fold4",
            "atelier_brush", "atelier_rail", "atelier_silk", "atelier_pin", "atelier_feather",
            "atelier_sew", "atelier_reveal",
            "fitting_dye", "fitting_off", "save_look", "kitten_skip",
            "board_move1", "board_move2", "board_move3", "board_move4",
            "board_finish1", "board_finish2", "board_finish3", "board_finish4",
            "pack_stuck",
        };

        static AudioSource oneShot;
        static AudioSource downThird, downFourth, upThird;
        static float catchEchoUntil;
        // Irregular order, no repeated sample across the loop and no gameplay RNG.
        static readonly byte[] MoveOrder = { 0, 1, 3, 2, 1, 0, 2, 3, 1, 2, 0, 3 };
        static int moveIndex;
        static float quickMoveUntil, columnAccentUntil;
        static readonly byte[] contactIndex = new byte[Files.Length];
        static AudioSource sting;
        static AudioSource celebration;
        static float celebrationUntil;
        static bool fadingCelebration;
        static AudioSource music;
        static AudioClip[] clips;
        static BgmId want = BgmId.Lobby;
        static bool heard;
        static string currentTrack;

        static readonly float[] nextAllowed = new float[Files.Length];
        static float nextFitting;
        static float duckUntil;
        static float bedLevel = 1f;
        static Suspension paused;

        [Flags]
        enum Suspension { Hide = 1, Interruption = 2, Ad = 4, Pause = 8, Focus = 16 }

        // Multiple OS events can overlap a video. Resume only when all are clear.
        sealed class AudioLifecycle : MonoBehaviour
        {
            void OnApplicationPause(bool value) => Suspend(Suspension.Pause, value);
            void OnApplicationFocus(bool value) => Suspend(Suspension.Focus, !value);

            void Update()
            {
                if (paused != 0) return;
                if (!heard && (Input.GetMouseButtonDown(0) || Input.touchCount > 0))
                {
                    heard = true;
                    ApplyBgm();
                }
                if (fadingCelebration)
                {
                    celebration.volume = Mathf.MoveTowards(celebration.volume, 0f, Time.unscaledDeltaTime * 6f);
                    if (celebration.volume <= 0f) ResetCelebration();
                }
                float now = Time.unscaledTime;
                float target = now < celebrationUntil ? .43f : now < duckUntil ? .68f : 1f;
                if (bedLevel == target) return;
                bedLevel = Mathf.MoveTowards(bedLevel, target, Time.unscaledDeltaTime * (target < 1f ? 6f : 1.25f));
                if (currentTrack != null) SetBedVolume(TrackVolume(want) * bedLevel);
            }
        }

        internal static void VideoActive(bool value) => Suspend(Suspension.Ad, value);

        static void Suspend(Suspension reason, bool value)
        {
            var before = paused;
            paused = value ? paused | reason : paused & ~reason;
            if (oneShot == null || (before == 0) == (paused == 0)) return;
            if (paused == 0)
            {
                if (heard) ApplyBgm();
                return;
            }
            oneShot.Stop();
            downThird.Stop();
            downFourth.Stop();
            upThird.Stop();
            quickMoveUntil = columnAccentUntil = catchEchoUntil = 0f;
            StopSting();
            ResetCelebration();
            StopBed();
            currentTrack = null;
            duckUntil = 0f;
            bedLevel = 1f;
        }

        public static void Fitting(ItemSlot slot, bool removing = false, bool dye = false)
        {
            if (!Application.isPlaying) return;
            Play(removing ? SfxId.TakeOff : dye ? SfxId.Dye :
                slot == ItemSlot.Hair ? SfxId.Pin : slot == ItemSlot.Wings ? SfxId.Feather : SfxId.Silk);
            if (Time.unscaledTime < nextFitting) return;
            nextFitting = Time.unscaledTime + .105f;
            WxBridge.Vibrate(WxBridge.Buzz.Light);
        }

        public static void Install()
        {
            if (oneShot != null) return;
            nextFitting = duckUntil = catchEchoUntil = 0;
            quickMoveUntil = columnAccentUntil = 0;
            moveIndex = 0;
            bedLevel = 1;
            paused = 0;
            Array.Clear(nextAllowed, 0, nextAllowed.Length);
            Array.Clear(contactIndex, 0, contactIndex.Length);
            var go = new GameObject("Sfx");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AudioListener>();
            AudioSource Voice(float pitch)
            {
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.pitch = pitch;
                return source;
            }
            // Fixed pitches keep a new contact from bending the tail of the last one.
            oneShot = Voice(1f);
            downThird = Voice(Mathf.Pow(2f, -3f / 12f));  // G to E
            downFourth = Voice(Mathf.Pow(2f, -5f / 12f)); // C to G
            upThird = Voice(Mathf.Pow(2f, 4f / 12f));     // C to E
            celebration = Voice(1f);
            ResetCelebration();
            music = go.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            music.spatialBlend = 0f;
            music.volume = 0.32f;
            heard = Application.isEditor;
            // Resolve short local assets behind the loading page, before the first touch.
            LoadClips();
            go.AddComponent<AudioLifecycle>();
#if DRESS_WX || DOUYIN_MINIGAME
            if (!Application.isEditor)
            {
                WxBridge.OnHide(() => Suspend(Suspension.Hide, true));
                WxBridge.OnShow(() => Suspend(Suspension.Hide, false));
#if DRESS_WX
                WeChatWASM.WX.OnAudioInterruptionBegin(_ => Suspend(Suspension.Interruption, true));
                WeChatWASM.WX.OnAudioInterruptionEnd(_ => Suspend(Suspension.Interruption, false));
#endif
            }
#endif
        }

        // One sound per accepted move. Keep rapid taps behind the column flourish.
        public static void BoardMove()
        {
            if (!Application.isPlaying) return;
            Install();
            if (paused != 0) return;
            float now = Time.unscaledTime;
            float scale = now < columnAccentUntil ? .60f : now < quickMoveUntil ? .80f : 1f;
            Play(SfxId.BoardMove1 + MoveOrder[moveIndex], scale);
            moveIndex = (moveIndex + 1) % MoveOrder.Length;
            quickMoveUntil = now + .58f;
        }

        public static void Play(SfxId id, float scale = 1f)
        {
            if (!Application.isPlaying) return;
            Install();
            if (paused != 0) return;
            AudioClip clip = Clip(id);
            if (clip == null) return;
            // Never let one sound mask the next kind of contact, even on a slow frame.
            float now = Time.unscaledTime;
            if (now < nextAllowed[(int)id]) return;
            nextAllowed[(int)id] = now + Gap(id);
            if (id >= SfxId.BoardFinish1 && id <= SfxId.BoardFinish4)
            {
                columnAccentUntil = now + .55f;
                duckUntil = Mathf.Max(duckUntil, columnAccentUntil);
            }
            if (id == SfxId.Win || id == SfxId.StageReward)
                duckUntil = Mathf.Max(duckUntil, now + clip.length);
            // A catch right behind a placement finishes the same musical gesture.
            // A standalone catch (e.g. cancelling a selection) still needs a full reply.
            if (id == SfxId.HangerClip) catchEchoUntil = now + .16f;
            if (id == SfxId.HandCatch && now < catchEchoUntil) scale *= .5f;
            AudioSource voice = ContactVoice(id);
            if (id == SfxId.Reveal || id == SfxId.Finale || id == SfxId.Confetti)
            {
                // The poppers can overlap the fanfare. Fade both together when
                // leaving the panel, without clipping the next tap or outfit.
                if (fadingCelebration) ResetCelebration();
                celebrationUntil = Mathf.Max(celebrationUntil, now + clip.length);
                voice = celebration;
            }
            voice.PlayOneShot(clip, Gain(id) * scale);
            heard = true;
            if (!StreamAudible()) ApplyBgm();
        }

        public static void FadeCelebration()
        {
            if (celebration == null || Time.unscaledTime >= celebrationUntil) return;
            fadingCelebration = true;
            celebrationUntil = 0f;
        }

        static void ResetCelebration()
        {
            celebration.Stop();
            celebration.volume = 1f;
            celebrationUntil = 0f;
            fadingCelebration = false;
        }

        static AudioSource ContactVoice(SfxId id)
        {
            if (id != SfxId.FabricLift && id != SfxId.HangerClip &&
                id != SfxId.Hop && id != SfxId.Land) return oneShot;
            int i = (int)id;
            int step = contactIndex[i];
            contactIndex[i] = (byte)((step + 1) % 4);
            // G G E E for pickups, C E C G for replies. Every note fits C major
            // even if dragging or cancelling changes the order of the two phrases.
            if (id == SfxId.FabricLift) return step < 2 ? oneShot : downThird;
            if (step == 1) return upThird;
            return step == 3 ? downFourth : oneShot;
        }

        static float Gap(SfxId id)
        {
            switch (id)
            {
                case SfxId.Hop: return .075f;
                case SfxId.HandCatch: return .075f;
                case SfxId.HangerClip: return .065f;
                case SfxId.Pin: case SfxId.Dye: case SfxId.Silk:
                case SfxId.Feather: case SfxId.TakeOff: return .085f;
                case SfxId.Kitten: case SfxId.Heart: return .18f;
                case SfxId.Deny: case SfxId.Claim: case SfxId.Unlock: return .12f;
                default: return .04f;
            }
        }

        /// <summary>失败提示和专车用独立声道，离开页面可以停掉，不会把按钮音一起掐掉。</summary>
        public static void PlaySting(SfxId id)
        {
            if (!Application.isPlaying) return;
            Install();
            if (paused != 0) return;
            heard = true;
            if (sting == null)
            {
                sting = oneShot.gameObject.AddComponent<AudioSource>();
                sting.playOnAwake = false;
                sting.spatialBlend = 0f;
            }
            AudioClip clip = Clip(id);
            if (clip == null) return;
            sting.Stop();
            sting.clip = clip;
            duckUntil = Mathf.Max(duckUntil, Time.unscaledTime + clip.length);
            sting.volume = Gain(id);
            sting.Play();
        }

        public static void StopSting()
        {
            if (sting != null && sting.isPlaying)
                sting.Stop();
        }

        /// <summary>连着叠好的列一列比一列高：C、D、E、G。</summary>
        public static void PlayClear(int combo)
        {
            switch (Mathf.Clamp(combo, 1, 4))
            {
                case 1: Play(SfxId.Clear); break;
                case 2: Play(SfxId.Clear2); break;
                case 3: Play(SfxId.Clear3); break;
                default: Play(SfxId.Clear4); break;
            }
        }

        public static void SetBgm(BgmId id)
        {
            want = id;
            if (!Application.isPlaying) return;
            Install();
            if (heard)
                ApplyBgm();
        }

        public static void BindClick(Button button, UnityAction action)
        {
            Bind(button, action, SfxId.Tap, true);
        }

        public static void BindSilent(Button button, UnityAction action)
        {
            Bind(button, action, SfxId.Tap, false);
        }

        static void Bind(Button button, UnityAction action, SfxId sound, bool play)
        {
            if (button == null || action == null) return;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() =>
            {
                if (play)
                    Play(sound);
                action();
            });
        }

        static string TrackName(BgmId id)
        {
            switch (id)
            {
                case BgmId.Lobby: return "bgm_lobby";
                case BgmId.Play: return "bgm_play";
                case BgmId.Event: return "bgm_event";
                default: return null;
            }
        }

        static float TrackVolume(BgmId id)
        {
            return id == BgmId.Lobby ? 0.32f : 0.26f;
        }

        static void ApplyBgm()
        {
            string name = TrackName(want);
            if (paused != 0) return;
            float vol = TrackVolume(want) * bedLevel;
            if (name == currentTrack && BedPlaying())
            {
                SetBedVolume(vol);
                // 上一拍没真正响起来（文件还在下，或被系统拦了），这次点击再试。
                if (!StreamAudible())
                    KickBed();
                return;
            }
            StopBed();
            currentTrack = name;
            if (name == null) return;
#if DOUYIN_MINIGAME
            if (!Application.isEditor)
            {
                music.volume = vol;
                DouyinBridge.MusicPlay(name, CdnManifest.Url("Audio/" + name), vol);
                return;
            }
#elif DRESS_WX
            if (!Application.isEditor)
            {
                PlayStream(name, vol);
                return;
            }
#endif
            AudioClip clip = EditorMusic != null ? EditorMusic(name) : null;
            if (clip == null) return;
            music.clip = clip;
            music.loop = true;
            music.volume = vol;
            music.Play();
        }

        static bool BedPlaying()
        {
#if DOUYIN_MINIGAME
            if (!Application.isEditor) return !string.IsNullOrEmpty(currentTrack);
#elif DRESS_WX
            if (!Application.isEditor)
                return streamOn && stream != null;
#endif
            return music != null && music.clip != null && music.isPlaying;
        }

        static bool StreamAudible()
        {
#if DOUYIN_MINIGAME
            if (!Application.isEditor) return DouyinBridge.MusicPlaying;
#elif DRESS_WX
            if (!Application.isEditor)
                return streamAudible;
#endif
            return music != null && music.isPlaying;
        }

        static void KickBed()
        {
#if DOUYIN_MINIGAME
            if (!Application.isEditor && !string.IsNullOrEmpty(currentTrack))
                DouyinBridge.MusicPlay(currentTrack, CdnManifest.Url("Audio/" + currentTrack), music.volume);
#elif DRESS_WX
            if (!Application.isEditor && stream != null)
                stream.Play();
#endif
        }

        static void SetBedVolume(float vol)
        {
#if DOUYIN_MINIGAME
            if (!Application.isEditor) DouyinBridge.MusicSetVolume(vol);
#elif DRESS_WX
            if (!Application.isEditor)
            {
                streamVol = vol;
                if (stream != null) stream.volume = vol;
                return;
            }
#endif
            if (music != null) music.volume = vol;
        }

        static void StopBed()
        {
#if DOUYIN_MINIGAME
            if (!Application.isEditor) DouyinBridge.MusicStop();
#elif DRESS_WX
            if (stream != null)
            {
                stream.Pause();
                stream.volume = 0f;
                stream = null;
                streamOn = false;
                streamAudible = false;
            }
#endif
            if (music != null && music.isPlaying)
                music.Stop();
            if (music != null)
                music.clip = null;
        }

        static AudioClip Clip(SfxId id)
        {
            int index = (int)id;
            if (clips == null || index < 0 || index >= clips.Length)
                return null;
            return clips[index];
        }

        static void LoadClips()
        {
            clips = new AudioClip[Files.Length];
            for (int i = 0; i < Files.Length; i++)
                clips[i] = Resources.Load<AudioClip>(Folder + Files[i]);
        }

#if DRESS_WX
        // 微信播放器不带 Unity 的网络音频模块。长音乐交给 InnerAudioContext，直接播云上的地址。
        // 每首只建一个，切走时暂停不销毁。
        static readonly Dictionary<string, WeChatWASM.WXInnerAudioContext> Streams =
            new Dictionary<string, WeChatWASM.WXInnerAudioContext>();
        static readonly HashSet<string> Ready = new HashSet<string>();
        static WeChatWASM.WXInnerAudioContext stream;
        static bool streamOn;
        static bool streamAudible;
        static float streamVol;

        static void PlayStream(string name, float vol)
        {
            stream = OpenStream(name);
            streamOn = true;
            streamVol = vol;
            stream.volume = vol;
            // 必须赶在这次点击里调用。等下载回调再播，iOS 会当成自动播放直接丢掉。
            stream.Play();
            WarmOthers(name);
        }

        static void WarmOthers(string playing)
        {
            if (playing != "bgm_lobby") OpenStream("bgm_lobby");
            if (playing != "bgm_play") OpenStream("bgm_play");
            if (playing != "bgm_event") OpenStream("bgm_event");
        }

        static WeChatWASM.WXInnerAudioContext OpenStream(string name)
        {
            if (Streams.TryGetValue(name, out var ctx)) return ctx;
            string url = CdnManifest.Url("Audio/" + name);
            ctx = WeChatWASM.WX.CreateInnerAudioContext(new WeChatWASM.InnerAudioContextParam
            {
                src = url,
                loop = true,
                volume = 0f,
                // 直接播网络地址。走缓存时缓存目录还没配好，下载会失败，音乐就一直不出声。
                needDownload = false,
            });
            ctx.OnCanplay(() =>
            {
                Ready.Add(name);
                if (paused == 0 && currentTrack == name && stream == ctx && streamOn)
                {
                    ctx.volume = streamVol;
                    ctx.Play();
                }
            });
            ctx.OnPlay(() =>
            {
                if (stream == ctx)
                    streamAudible = true;
            });
            ctx.OnError(e =>
            {
                if (stream == ctx)
                    streamAudible = false;
                Debug.LogWarning("[一裙又一裙] " + name + " 音乐拉取失败 " + e.errCode);
            });
            Streams[name] = ctx;
            return ctx;
        }
#endif

        static float Gain(SfxId id)
        {
            switch (id)
            {
                case SfxId.BoardMove1: case SfxId.BoardMove2:
                case SfxId.BoardMove3: case SfxId.BoardMove4: return .17f;
                case SfxId.BoardFinish1: return .49f;
                case SfxId.BoardFinish2: return .40f;
                case SfxId.BoardFinish3: return .41f;
                case SfxId.BoardFinish4: return .47f;
                case SfxId.FabricLift: return .18f;
                case SfxId.HandCatch: return .19f;
                case SfxId.HangerClip: return .235f;
                case SfxId.Whoosh: case SfxId.Craft: return .17f;
                case SfxId.Hop: case SfxId.Drop: return .15f;
                case SfxId.Tap: case SfxId.Popup: case SfxId.Deny:
                case SfxId.Gate: case SfxId.Cover: return .21f;
                case SfxId.Rail: case SfxId.Silk: return .26f;
                case SfxId.Sew: return .30f;
                case SfxId.DealIn: case SfxId.Pack: return .23f;
                case SfxId.Seat: return .28f;
                case SfxId.Pin: case SfxId.Dye: case SfxId.TakeOff: return .20f;
                case SfxId.Feather: return .24f;
                case SfxId.GiftPop: return .16f;
                case SfxId.GiftLand: return .16f;
                case SfxId.Confetti: return .52f;
                case SfxId.Reveal: return .52f;
                case SfxId.Finale: return .54f;
                case SfxId.Alarm: case SfxId.Stuck: case SfxId.PackStuck: return .46f;
                case SfxId.Win: return .40f;
                case SfxId.Fold1: case SfxId.Fold2: case SfxId.Fold3: case SfxId.Fold4:
                case SfxId.Clear: case SfxId.Clear2: case SfxId.Clear3: case SfxId.Clear4:
                    return .30f;
                case SfxId.SaveLook: return .32f;
                case SfxId.StageReward: return .36f;
                case SfxId.CarArrive: return .45f;
                case SfxId.CarDepart: return .40f;
                default: return .25f;
            }
        }
    }
}
