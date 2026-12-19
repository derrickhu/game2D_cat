var DouyinBridgeLib = {
  $DouyinHost: {
    inited: false,
    fromSidebar: 0,
    launchScene: '',
    launchReferrer: '',
    launchQueryJson: '{}',
    ads: {},
    adBusy: false,
    activeUnit: "",
    adRequest: 0,
    shareInstalled: false,
    shareTitle: '一裙又一裙',
    shareQuery: '',
    streams: {},
    activeStreamName: '',
    activeStreamVol: 0,
    streamPlaying: false,
    streamDucked: false,
    recorder: null,
    recActive: false,
    recStartAt: 0,
    recVideoPath: '',
    recDurationMs: 0,
    armedShortcutAt: 0,
    lastShortcutAt: 0,
    armedProfileAt: 0,
    lastProfileAt: 0,
    touchStartX: 0,
    touchStartY: 0,

    tt: function () {
      if (typeof tt !== 'undefined' && tt) return tt;
      if (typeof GameGlobal !== 'undefined' && GameGlobal) {
        if (GameGlobal.tt) return GameGlobal.tt;
        if (GameGlobal.__tt) return GameGlobal.__tt;
      }
      return null;
    },

    wxOnly: function () {
      if (this.tt()) return null;
      if (typeof wx !== 'undefined' && wx) return wx;
      if (typeof GameGlobal !== 'undefined' && GameGlobal && GameGlobal.wx) return GameGlobal.wx;
      return null;
    },

    send: function (type, ok, data) {
      var payload = JSON.stringify({
        type: type,
        ok: ok ? 1 : 0,
        data: data == null ? '' : String(data)
      });
      try {
        if (typeof SendMessage === 'function') {
          SendMessage('DouyinBridge', 'OnJsEvent', payload);
          return;
        }
        if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && typeof GameGlobal.Module.SendMessage === 'function') {
          GameGlobal.Module.SendMessage('DouyinBridge', 'OnJsEvent', payload);
        }
      } catch (e) {}
    },

    // 抖音侧边栏官方提审 3 字段强合规校验：
    // 严格同时满足 scene === '021036' && launch_from === 'homepage' && location === 'sidebar_card'
    isSidebarOpts: function (res) {
      if (!res) return false;
      var sc = String(res.scene == null ? '' : res.scene);
      var lf = String(res.launch_from || res.launchFrom || '');
      var loc = String(res.location || '');
      return sc === '021036' && lf === 'homepage' && loc === 'sidebar_card';
    },

    captureLaunch: function (res) {
      if (!res) return;
      try {
        if (res.scene != null && String(res.scene).length > 0) {
          this.launchScene = String(res.scene);
        }
        if (res.referrerInfo && res.referrerInfo.appId) {
          this.launchReferrer = String(res.referrerInfo.appId);
        }
        if (res.query && typeof res.query === 'object') {
          this.launchQueryJson = JSON.stringify(res.query);
        }
      } catch (e) {}
    },

    ensureInit: function () {
      if (this.inited) return;
      this.inited = true;
      var t = this.tt();
      if (!t) return;
      var self = this;

      try {
        if (typeof t.getLaunchOptionsSync === 'function') {
          var launch = t.getLaunchOptionsSync();
          self.captureLaunch(launch);
          if (self.isSidebarOpts(launch)) self.fromSidebar = 1;
        }
      } catch (e) {}

      try {
        if (typeof t.onShow === 'function') {
          t.onShow(function (res) {
            self.captureLaunch(res);
            var sidebarHit = self.isSidebarOpts(res);
            self.fromSidebar = sidebarHit ? 1 : 0;
            self.resumeStreamOnShow();
            self.queryShortcut();
            if (sidebarHit) {
              self.send('sidebar_show', 1, self.launchScene);
            } else {
              self.send('app_show', 1, self.launchScene);
            }
          });
        }
      } catch (e) {}

      try {
        if (typeof t.onHide === 'function') {
          t.onHide(function () {
            self.pauseStreamOnHide();
            self.send('app_hide', 1, '');
          });
        }
      } catch (e) {}

      try {
        if (typeof t.onTouchStart === 'function') {
          t.onTouchStart(function (res) {
            var p = res && res.touches && res.touches[0];
            if (p) {
              self.touchStartX = p.clientX || p.pageX || 0;
              self.touchStartY = p.clientY || p.pageY || 0;
            }
          });
        }
        if (typeof t.onTouchCancel === 'function') {
          t.onTouchCancel(function () {
            self.armedShortcutAt = 0;
            self.armedProfileAt = 0;
          });
        }
        if (typeof t.onTouchEnd === 'function') {
          t.onTouchEnd(function (res) {
            var p = res && res.changedTouches && res.changedTouches[0];
            if (p) {
              var dx = (p.clientX || p.pageX || 0) - self.touchStartX;
              var dy = (p.clientY || p.pageY || 0) - self.touchStartY;
              if (dx * dx + dy * dy > 36 * 36) {
                self.armedShortcutAt = 0;
                self.armedProfileAt = 0;
                return;
              }
            }
            if (self.armedShortcutAt > 0 && Date.now() - self.armedShortcutAt <= 2500) {
              self.armedShortcutAt = 0;
              self.lastShortcutAt = Date.now();
              self.invokeAddShortcut(false);
              return;
            }
            if (self.armedProfileAt > 0 && Date.now() - self.armedProfileAt <= 2500) {
              self.armedProfileAt = 0;
              self.lastProfileAt = Date.now();
              self.invokeUserProfile();
              return;
            }
          });
        }
      } catch (e) {}
    },

    queryShortcut: function () {
      var t = this.tt();
      if (!t || typeof t.checkShortcut !== 'function') {
        this.send('shortcut_state', 0, 'no_api');
        return;
      }
      var self = this;
      try {
        t.checkShortcut({
          success: function (res) {
            var exist = !!(res && res.status && res.status.exist);
            self.send('shortcut_state', exist ? 1 : 0, '');
          },
          fail: function () {
            self.send('shortcut_state', 0, '');
          }
        });
      } catch (e) {
        self.send('shortcut_state', 0, '');
      }
    },

    invokeAddShortcut: function (allowGestureFallback) {
      var t = this.tt();
      if (!t || typeof t.addShortcut !== 'function') {
        this.send('shortcut_add', 0, '当前客户端暂不支持添加桌面');
        return;
      }
      var self = this;
      try {
        t.addShortcut({
          success: function () {
            self.send('shortcut_add', 1, '');
          },
          fail: function (err) {
            var code = err && (err.errNo || err.errCode || 0);
            var msg = (err && err.errMsg) ? String(err.errMsg) : '添加桌面未完成';
            if (allowGestureFallback && (String(code) === '21500' || /21500|gesture|user\s*tap/i.test(msg))) {
              self.send('shortcut_add', 0, 'gesture_retry');
              return;
            }
            self.send('shortcut_add', 0, msg);
          }
        });
      } catch (e) {
        self.send('shortcut_add', 0, String(e));
      }
    },

    invokeUserProfile: function () {
      var t = this.tt();
      if (!t) {
        this.send('user_profile', 0, 'not_dy');
        return;
      }
      var self = this;
      var emitUser = function (u) {
        var nick = String((u && u.nickName) || '').trim();
        var av = String((u && u.avatarUrl) || '').trim();
        if (/^http:\/\//i.test(av)) av = 'https://' + av.slice(7);
        if (!nick && !av) {
          self.send('user_profile', 0, 'empty');
          return;
        }
        self.send('user_profile', 1, JSON.stringify({ nickName: nick, avatarUrl: av }));
      };
      var fallbackGetInfo = function () {
        if (typeof t.getUserInfo !== 'function') {
          self.send('user_profile', 0, 'no_api');
          return;
        }
        try {
          t.getUserInfo({
            withCredentials: false,
            success: function (res) {
              if (res && res.userInfo) emitUser(res.userInfo);
              else self.send('user_profile', 0, 'empty');
            },
            fail: function (err) {
              self.send('user_profile', 0, (err && err.errMsg) || 'getUserInfo_fail');
            }
          });
        } catch (e2) {
          self.send('user_profile', 0, String(e2));
        }
      };

      if (typeof t.getUserProfile === 'function') {
        try {
          t.getUserProfile({
            force: true,
            desc: '用于展示排行榜昵称与头像',
            success: function (res) {
              if (res && res.userInfo && (res.userInfo.nickName || res.userInfo.avatarUrl)) {
                emitUser(res.userInfo);
              } else {
                fallbackGetInfo();
              }
            },
            fail: function (err) {
              var msg = (err && err.errMsg) ? String(err.errMsg) : '';
              if (/cancel|deny|auth/i.test(msg)) {
                self.send('user_profile', 0, msg);
              } else {
                fallbackGetInfo();
              }
            }
          });
          return;
        } catch (e) {}
      }

      if (typeof t.authorize === 'function') {
        try {
          t.authorize({
            scope: 'scope.userInfo',
            success: fallbackGetInfo,
            fail: function (err) {
              self.send('user_profile', 0, (err && err.errMsg) || 'auth deny');
            }
          });
          return;
        } catch (e3) {}
      }
      fallbackGetInfo();
    },

    ensureStream: function (name, url) {
      var t = this.tt();
      if (!t || typeof t.createInnerAudioContext !== 'function' || !url) return null;
      var cur = this.streams[name];
      if (cur && cur.__url === url) return cur;
      if (cur) {
        try { cur.destroy(); } catch (e) {}
      }
      var ctx = t.createInnerAudioContext();
      ctx.__url = url;
      ctx.loop = true;
      ctx.obeyMuteSwitch = true;
      ctx.volume = 0;
      ctx.src = url;
      if (typeof ctx.onError === 'function') {
        ctx.onError(function (err) {
          console.warn('[DouyinAudio] stream error:', name, err && err.errMsg);
        });
      }
      this.streams[name] = ctx;
      return ctx;
    },

    pauseStreamOnHide: function () {
      var cur = this.activeStreamName ? this.streams[this.activeStreamName] : null;
      if (!cur) return;
      try { cur.pause(); } catch (e) {}
    },

    resumeStreamOnShow: function () {
      if (!this.streamPlaying || this.streamDucked) return;
      var cur = this.activeStreamName ? this.streams[this.activeStreamName] : null;
      if (!cur) return;
      try {
        cur.volume = this.activeStreamVol;
        cur.play();
      } catch (e) {}
    },

    ensureRecorder: function () {
      if (this.recorder) return this.recorder;
      var t = this.tt();
      if (!t || typeof t.getGameRecorderManager !== 'function') return null;
      var self = this;
      try {
        var rec = t.getGameRecorderManager();
        if (!rec) return null;
        if (typeof rec.onStart === 'function') {
          rec.onStart(function () {
            self.recActive = true;
            self.recStartAt = Date.now();
            self.recVideoPath = '';
            self.recDurationMs = 0;
            self.send('rec_start', 1, '');
          });
        }
        if (typeof rec.onStop === 'function') {
          rec.onStop(function (res) {
            self.recActive = false;
            var dur = self.recStartAt > 0 ? Math.max(0, Date.now() - self.recStartAt) : 0;
            self.recDurationMs = dur;
            self.recVideoPath = (res && res.videoPath) ? String(res.videoPath) : '';
            var valid = self.recVideoPath.length > 0 && dur >= 3000;
            self.send('rec_stop', valid ? 1 : 0, dur + '|' + self.recVideoPath);
          });
        }
        if (typeof rec.onError === 'function') {
          rec.onError(function (err) {
            self.recActive = false;
            self.send('rec_error', 0, (err && err.errMsg) || 'rec_error');
          });
        }
        this.recorder = rec;
        return rec;
      } catch (e) {
        return null;
      }
    }
  },

  Douyin_Init: function () {
    DouyinHost.ensureInit();
  },

  Douyin_MusicPlaying: function () {
    var s = DouyinHost.streams[DouyinHost.activeStreamName];
    return s && DouyinHost.streamPlaying && !s.paused ? 1 : 0;
  },
  Douyin_Vibrate: function (level) {
    var t = DouyinHost.tt();
    try { if (t && t.vibrateShort) t.vibrateShort({ type: ['light','medium','heavy'][level] || 'light' }); } catch (_) {}
  },
  Douyin_Exit: function () {
    var t = DouyinHost.tt();
    if (t && t.exitMiniProgram) t.exitMiniProgram({});
  },
  Douyin_GetHost: function () {
    DouyinHost.ensureInit();
    if (DouyinHost.tt()) return 1;
    if (DouyinHost.wxOnly()) return 2;
    return 0;
  },

  Douyin_IsDevtools: function () {
    var t = DouyinHost.tt();
    if (!t || typeof t.getSystemInfoSync !== 'function') return 0;
    try {
      var info = t.getSystemInfoSync();
      return info && String(info.platform || '').toLowerCase() === 'devtools' ? 1 : 0;
    } catch (e) {
      return 0;
    }
  },

  Douyin_IsLaunchedFromSidebar: function () {
    DouyinHost.ensureInit();
    return DouyinHost.fromSidebar ? 1 : 0;
  },

  Douyin_GetLaunchInfo: function (outBuf, bufLen) {
    DouyinHost.ensureInit();
    try {
      var str = JSON.stringify({
        scene: DouyinHost.launchScene || '',
        referrerAppId: DouyinHost.launchReferrer || '',
        queryJson: DouyinHost.launchQueryJson || '{}'
      });
      stringToUTF8(str, outBuf, bufLen);
      return 1;
    } catch (e) {
      return 0;
    }
  },

  Douyin_GetSafeArea: function (outBuf, bufLen) {
    var t = DouyinHost.tt();
    if (!t || typeof t.getSystemInfoSync !== 'function') return 0;
    try {
      var info = t.getSystemInfoSync() || {};
      var sw = Number(info.screenWidth || info.windowWidth || 0);
      var sh = Number(info.screenHeight || info.windowHeight || 0);
      var dpr = Number(info.pixelRatio || 1);
      if (sw < 1 || sh < 1) return 0;
      var sa = info.safeArea || {};
      var safeTop = Number(sa.top || info.statusBarHeight || 0);
      var safeBottom = sa.bottom ? Math.max(0, sh - Number(sa.bottom)) : 0;
      var menuBottom = 0;
      if (typeof t.getMenuButtonBoundingClientRect === 'function') {
        try {
          var rect = t.getMenuButtonBoundingClientRect();
          if (rect && rect.bottom > 0) menuBottom = Number(rect.bottom);
        } catch (e2) {}
      }
      var str = sw + ',' + sh + ',' + safeTop + ',' + safeBottom + ',' + menuBottom + ',' + dpr;
      stringToUTF8(str, outBuf, bufLen);
      return 1;
    } catch (e) {
      return 0;
    }
  },

  Douyin_CheckSidebar: function () {
    var t = DouyinHost.tt();
    if (!t || typeof t.checkScene !== 'function') {
      DouyinHost.send('sidebar_sup', 0, 'no_api');
      return;
    }
    try {
      t.checkScene({
        scene: 'sidebar',
        success: function (res) {
          var ok = !!(res && (res.isExist === true || res.isExist === 1));
          DouyinHost.send('sidebar_sup', ok ? 1 : 0, '');
        },
        fail: function (err) {
          DouyinHost.send('sidebar_sup', 0, (err && err.errMsg) || '');
        }
      });
    } catch (e) {
      DouyinHost.send('sidebar_sup', 0, String(e));
    }
  },

  Douyin_NavigateSidebar: function () {
    var t = DouyinHost.tt();
    if (!t || typeof t.navigateToScene !== 'function') {
      DouyinHost.send('sidebar_nav', 0, 'no_api');
      return;
    }
    try {
      t.navigateToScene({
        scene: 'sidebar',
        success: function () {
          DouyinHost.send('sidebar_nav', 1, '');
        },
        fail: function (err) {
          DouyinHost.send('sidebar_nav', 0, (err && err.errMsg) || 'navigate_fail');
        }
      });
    } catch (e) {
      DouyinHost.send('sidebar_nav', 0, String(e));
    }
  },

  Douyin_CheckShortcut: function () {
    DouyinHost.queryShortcut();
  },

  Douyin_ArmAddShortcut: function () {
    DouyinHost.ensureInit();
    DouyinHost.armedShortcutAt = Date.now();
  },

  Douyin_DisarmAddShortcut: function () {
    DouyinHost.armedShortcutAt = 0;
  },

  Douyin_AddShortcut: function () {
    DouyinHost.ensureInit();
    if (Date.now() - (DouyinHost.lastShortcutAt || 0) < 600) return;
    DouyinHost.armedShortcutAt = 0;
    DouyinHost.invokeAddShortcut(true);
  },

  Douyin_Login: function () {
    var t = DouyinHost.tt();
    if (!t || typeof t.login !== 'function') {
      DouyinHost.send('login', 0, 'no_tt_login');
      return;
    }
    try {
      t.login({
        force: false,
        success: function (res) {
          var code = (res && res.code) ? String(res.code) : '';
          var anon = (res && res.anonymousCode) ? String(res.anonymousCode) : '';
          if (code) DouyinHost.send('login', 1, code + '|' + anon);
          else DouyinHost.send('login', 0, 'empty_code');
        },
        fail: function (err) {
          DouyinHost.send('login', 0, (err && err.errMsg) || 'tt.login fail');
        }
      });
    } catch (e) {
      DouyinHost.send('login', 0, String(e));
    }
  },

  Douyin_ShowRewardedAd: function (unitPtr) {
    var t = DouyinHost.tt();
    var unit = UTF8ToString(unitPtr || 0);
    if (!t || typeof t.createRewardedVideoAd !== 'function' || !unit) {
      DouyinHost.send('ad_error', 0, 'no_rewarded_ad_api');
      return;
    }
    if (DouyinHost.adBusy) return;
    var request = ++DouyinHost.adRequest;
    var active = function () { return request === DouyinHost.adRequest && DouyinHost.adBusy; };
    DouyinHost.activeUnit = unit;
    try {
      var ad = DouyinHost.ads[unit];
      if (!ad) {
        // 抖音严格不传 multiton，按 adUnitId 单例复用
        ad = t.createRewardedVideoAd({ adUnitId: unit });
        ad.onClose(function (res) {
          if (!DouyinHost.adBusy || DouyinHost.activeUnit !== unit) return;
          DouyinHost.adBusy = false;
          var ended = !!(res && res.isEnded === true);
          DouyinHost.send('ad_closed', ended ? 1 : 0, unit);
          try { ad.load().catch(function () {}); } catch (e2) {}
        });
        ad.onError(function (err) {
          var msg = err ? ((err.errCode || '') + ' ' + (err.errMsg || '')).trim() : 'ad_error';
          console.warn('[DouyinAds] error:', msg);
          if (DouyinHost.adBusy && DouyinHost.activeUnit === unit) {
            DouyinHost.adBusy = false;
            DouyinHost.send('ad_error', 0, msg);
          }
        });
        DouyinHost.ads[unit] = ad;
      }
      DouyinHost.adBusy = true;
      var failShow = function (err) {
        if (!active()) return;
        DouyinHost.adBusy = false;
        var msg = err ? ((err.errCode || '') + ' ' + (err.errMsg || '')).trim() : 'show_fail';
        DouyinHost.send('ad_error', 0, msg);
      };
      ad.show().then(function () {
        if (active()) DouyinHost.send('ad_shown', 1, unit);
      }).catch(function () {
        if (!active()) return;
        ad.load().then(function () {
          if (active()) return ad.show();
        }).then(function () {
          if (active()) DouyinHost.send('ad_shown', 1, unit);
        }).catch(failShow);
      });
    } catch (e) {
      DouyinHost.adBusy = false;
      DouyinHost.send('ad_error', 0, String(e));
    }
  },

  Douyin_SubmitRank: function (cleared) {
    var t = DouyinHost.tt();
    if (!t || typeof t.setImRankData !== 'function' || !(cleared > 0)) return;
    try {
      t.setImRankData({ dataType: 0, value: String(cleared), zoneId: 'dresssort_tt',
        fail: function () { console.warn('[Douyin] rank submit unavailable'); } });
    } catch (_) {}
  },

  Douyin_ShowRank: function () {
    var t = DouyinHost.tt();
    if (!t || typeof t.getImRankList !== 'function') return 0;
    try {
      t.getImRankList({ dataType: 0, rankType: 'all', relationType: 'all', zoneId: 'dresssort_tt',
        rankTitle: '衣橱闯关榜', suffix: '关',
        fail: function () {
          if (t.showToast) t.showToast({ title: '排行榜暂时不可用', icon: 'none' });
        } });
      return 1;
    } catch (_) { return 0; }
  },

  Douyin_InstallShare: function (titlePtr, queryPtr) {
    var t = DouyinHost.tt();
    if (!t) return;
    DouyinHost.shareTitle = UTF8ToString(titlePtr || 0) || '一裙又一裙';
    DouyinHost.shareQuery = UTF8ToString(queryPtr || 0) || '';
    if (DouyinHost.shareInstalled) return;
    DouyinHost.shareInstalled = true;
    try {
      if (typeof t.showShareMenu === 'function') {
        t.showShareMenu({
          success: function () {},
          fail: function () {}
        });
      }
      if (typeof t.onShareAppMessage === 'function') {
        t.onShareAppMessage(function () {
          return {
            title: DouyinHost.shareTitle,
            imageUrl: 'images/share_01.jpg',
            query: DouyinHost.shareQuery
          };
        });
      }
    } catch (e) {}
  },

  Douyin_ShareAppMessage: function (titlePtr, queryPtr) {
    var t = DouyinHost.tt();
    var title = UTF8ToString(titlePtr || 0) || DouyinHost.shareTitle || '一裙又一裙';
    var query = UTF8ToString(queryPtr || 0) || '';
    if (!t || typeof t.shareAppMessage !== 'function') {
      DouyinHost.send('share_res', 0, 'no_api');
      return;
    }
    try {
      t.shareAppMessage({
        title: title,
        imageUrl: 'images/share_01.jpg',
        query: query,
        success: function () {
          DouyinHost.send('share_res', 1, '');
        },
        fail: function (err) {
          DouyinHost.send('share_res', 0, (err && err.errMsg) || 'cancel');
        }
      });
    } catch (e) {
      DouyinHost.send('share_res', 0, String(e));
    }
  },

  Douyin_SetClipboard: function (textPtr) {
    var t = DouyinHost.tt();
    var data = UTF8ToString(textPtr || 0) || '';
    if (!t || typeof t.setClipboardData !== 'function' || !data) return;
    try {
      t.setClipboardData({ data: data });
    } catch (e) {}
  },

  Douyin_NavigateMiniProgram: function (appIdPtr, pathPtr) {
    var t = DouyinHost.tt();
    var appId = UTF8ToString(appIdPtr || 0) || '';
    var pathStr = UTF8ToString(pathPtr || 0) || '';
    if (!t || typeof t.navigateToMiniProgram !== 'function' || !appId) {
      DouyinHost.send('nav_mp', 0, 'no_api');
      return;
    }
    try {
      t.navigateToMiniProgram({
        appId: appId,
        path: pathStr,
        success: function () { DouyinHost.send('nav_mp', 1, 'ok'); },
        fail: function (err) { DouyinHost.send('nav_mp', 0, (err && err.errMsg) || 'fail'); }
      });
    } catch (e) {
      DouyinHost.send('nav_mp', 0, String(e));
    }
  },

  Douyin_ArmUserProfile: function () {
    DouyinHost.ensureInit();
    DouyinHost.armedProfileAt = Date.now();
  },

  Douyin_DisarmUserProfile: function () {
    DouyinHost.armedProfileAt = 0;
  },

  Douyin_RequestUserProfile: function () {
    DouyinHost.ensureInit();
    if (Date.now() - (DouyinHost.lastProfileAt || 0) < 600) return;
    DouyinHost.armedProfileAt = 0;
    DouyinHost.invokeUserProfile();
  },

  Douyin_AskOpenSetting: function (contentPtr) {
    var t = DouyinHost.tt();
    var content = UTF8ToString(contentPtr || 0) || '请前往设置打开「用户信息」权限';
    if (!t || typeof t.showModal !== 'function') {
      DouyinHost.send('open_setting', 0, 'no_api');
      return;
    }
    try {
      t.showModal({
        title: '需要你的授权',
        content: content,
        confirmText: '去设置',
        cancelText: '取消',
        showCancel: true,
        success: function (m) {
          if (!m || !m.confirm || typeof t.openSetting !== 'function') {
            DouyinHost.send('open_setting', 0, 'cancel');
            return;
          }
          t.openSetting({
            success: function (s) {
              var ok = !!(s && s.authSetting && s.authSetting['scope.userInfo']);
              DouyinHost.send('open_setting', ok ? 1 : 0, '');
            },
            fail: function () {
              DouyinHost.send('open_setting', 0, 'fail');
            }
          });
        },
        fail: function () {
          DouyinHost.send('open_setting', 0, 'fail');
        }
      });
    } catch (e) {
      DouyinHost.send('open_setting', 0, String(e));
    }
  },

  Douyin_MusicWarm: function (namePtr, urlPtr) {
    var name = UTF8ToString(namePtr || 0) || '';
    var url = UTF8ToString(urlPtr || 0) || '';
    if (!name || !url) return;
    try { DouyinHost.ensureStream(name, url); } catch (e) {}
  },

  Douyin_MusicPlay: function (namePtr, urlPtr, vol) {
    var name = UTF8ToString(namePtr || 0) || '';
    var url = UTF8ToString(urlPtr || 0) || '';
    if (!name || !url) return;
    try {
      if (DouyinHost.activeStreamName && DouyinHost.activeStreamName !== name) {
        var prev = DouyinHost.streams[DouyinHost.activeStreamName];
        if (prev) {
          try { prev.pause(); prev.volume = 0; } catch (e0) {}
        }
      }
      var ctx = DouyinHost.ensureStream(name, url);
      if (!ctx) return;
      DouyinHost.activeStreamName = name;
      DouyinHost.activeStreamVol = Math.max(0, Math.min(1, Number(vol) || 0));
      DouyinHost.streamPlaying = true;
      ctx.volume = DouyinHost.streamDucked ? 0 : DouyinHost.activeStreamVol;
      if (!DouyinHost.streamDucked) ctx.play();
    } catch (e) {}
  },

  Douyin_MusicStop: function () {
    DouyinHost.streamPlaying = false;
    var cur = DouyinHost.activeStreamName ? DouyinHost.streams[DouyinHost.activeStreamName] : null;
    if (cur) {
      try { cur.pause(); cur.volume = 0; } catch (e) {}
    }
    DouyinHost.activeStreamName = '';
  },

  Douyin_MusicSetVolume: function (vol) {
    DouyinHost.activeStreamVol = Math.max(0, Math.min(1, Number(vol) || 0));
    var cur = DouyinHost.activeStreamName ? DouyinHost.streams[DouyinHost.activeStreamName] : null;
    if (!cur) return;
    try {
      cur.volume = DouyinHost.streamDucked ? 0 : DouyinHost.activeStreamVol;
    } catch (e) {}
  },

  Douyin_MusicSetDuck: function (duck) {
    DouyinHost.streamDucked = !!duck;
    var cur = DouyinHost.activeStreamName ? DouyinHost.streams[DouyinHost.activeStreamName] : null;
    if (!cur) return;
    try {
      if (DouyinHost.streamDucked) {
        cur.pause();
      } else if (DouyinHost.streamPlaying) {
        cur.volume = DouyinHost.activeStreamVol;
        cur.play();
      }
    } catch (e) {}
  },

  Douyin_RecorderStart: function (durationSec) {
    var rec = DouyinHost.ensureRecorder();
    if (!rec || DouyinHost.recActive) return;
    try {
      var sec = Math.max(10, Math.min(300, Number(durationSec) || 120));
      rec.start({ duration: sec });
    } catch (e) {}
  },

  Douyin_RecorderClip: function (beforeSec, afterSec) {
    var rec = DouyinHost.ensureRecorder();
    if (!rec || !DouyinHost.recActive || typeof rec.recordClip !== 'function') return;
    try {
      rec.recordClip({ timeRange: [Math.max(1, Number(beforeSec) || 2), Math.max(1, Number(afterSec) || 3)] });
    } catch (e) {}
  },

  Douyin_RecorderStop: function () {
    var rec = DouyinHost.ensureRecorder();
    if (!rec || !DouyinHost.recActive) return;
    try { rec.stop(); } catch (e) {}
  },

  Douyin_RecorderShare: function (titlePtr, topicsCsvPtr) {
    var t = DouyinHost.tt();
    var title = UTF8ToString(titlePtr || 0) || '一裙又一裙高光时刻';
    var topicsCsv = UTF8ToString(topicsCsvPtr || 0) || '一裙又一裙,换装收纳,抖音小游戏';
    if (!t || typeof t.shareAppMessage !== 'function') {
      DouyinHost.send('video_share', 0, 'no_api');
      return;
    }
    if (!DouyinHost.recVideoPath || DouyinHost.recDurationMs < 3000) {
      DouyinHost.send('video_share', 0, 'short_video');
      return;
    }
    var topics = [];
    var parts = topicsCsv.split(',');
    for (var i = 0; i < parts.length; i++) {
      var s = String(parts[i] || '').trim();
      if (s) topics.push(s);
    }
    try {
      t.shareAppMessage({
        channel: 'video',
        title: title,
        extra: {
          videoPath: DouyinHost.recVideoPath,
          videoTopics: topics
        },
        success: function () {
          DouyinHost.send('video_share', 1, '');
        },
        fail: function (err) {
          DouyinHost.send('video_share', 0, (err && err.errMsg) || 'cancel');
        }
      });
    } catch (e) {
      DouyinHost.send('video_share', 0, String(e));
    }
  }
};

autoAddDeps(DouyinBridgeLib, '$DouyinHost');
mergeInto(LibraryManager.library, DouyinBridgeLib);
