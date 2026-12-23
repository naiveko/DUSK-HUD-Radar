using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DuskNearestGuide
{
    [BepInPlugin(PluginGuid, "DUSK 最近目标指引", PluginVersion)]
    public class DuskGuidePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.gugu.dusk.guide";
        public const string PluginVersion = "1.1.0";

        private void Awake()
        {
            DuskGuideRuntime.Initialize(Logger, Config);

            GameObject host = new GameObject("DuskGuideHost");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<DuskGuideBehaviour>();

            Logger.LogInfo("DUSK 最近目标指引 v" + PluginVersion + " 已加载。F8 开关，配置：" + Config.ConfigFilePath);
        }
    }

    public class DuskGuideBehaviour : MonoBehaviour
    {
        private void Update()
        {
            DuskGuideRuntime.Tick();
        }

        private void OnGUI()
        {
            DuskGuideRuntime.DrawOnGUI();
        }
    }

    public static class DuskGuideRuntime
    {
        private const string TagEnemy = "EnemyTag";
        private const string TagScarecrowSpawner = "ScarecrowSpawnerTag";
        private const string TagSecret = "SecretTag";
        private const string TagRedKey = "RedKeyTag";
        private const string TagBlueKey = "BlueKeyTag";
        private const string TagYellowKey = "YellowKeyTag";

        private static readonly Color EnemyColor = new Color(1f, 0.25f, 0.22f);
        private static readonly Color SecretColor = new Color(1f, 0.86f, 0.18f);
        private static readonly Color KeyColor = new Color(0.25f, 0.95f, 0.62f);
        private static readonly Color AccentCyan = new Color(0.55f, 0.95f, 1f);
        private static readonly Color DimTextColor = new Color(0.62f, 0.64f, 0.68f, 0.9f);

        private static ManualLogSource logger;
        private static ConfigEntry<bool> cfgEnabled;
        private static ConfigEntry<bool> cfgShowEnemies;
        private static ConfigEntry<bool> cfgShowSecrets;
        private static ConfigEntry<bool> cfgShowKeys;
        private static ConfigEntry<bool> cfgShowDistance;
        private static ConfigEntry<bool> cfgShowSummary;
        private static ConfigEntry<float> cfgMarkerScale;
        private static ConfigEntry<KeyCode> cfgToggleKey;
        private static ConfigEntry<bool> cfgVerboseLog;

        private static bool visible;
        private static bool inGame;
        private static bool toggleInitialized;
        private static bool toggleKeyWasDown;
        private static int cachedToggleVk;
        private static int cachedToggleKeyValue = -1;

        private static Texture2D pixel;
        private static Texture2D arrowTex;
        private static Font uiFont;
        private static GUIStyle labelStyle;
        private static GUIStyle summaryStyle;
        private static int styleFontSize = -1;
        private static bool resourcesReady;
        private static readonly List<Rect> placedLabels = new List<Rect>(8);
        private static readonly string[] summaryTexts = new string[3];
        private static readonly Color[] summaryColors = new Color[3];
        private static readonly bool[] summaryActive = new bool[3];
        private static readonly float[] summaryWidths = new float[3];

        private static GameObject currentPlayer;
        private static InGameMenuScript cachedMenu;
        private static string currentSceneName = "";
        private static Camera cachedCamera;

        private static float nextScanTime;
        private static float lastVerboseLogTime;
        private static float lastErrorLogTime;
        private static float toastUntil;

        private static bool hasEnemy;
        private static GameObject nearestEnemy;
        private static Vector3 nearestEnemyPoint;
        private static float nearestEnemyDist;
        private static bool nearestEnemyBoss;
        private static string nearestEnemyName = "";
        private static bool nearestEnemyIsSpawner;
        private static int aliveEnemyCount;
        private static int spawnerEnemyCount;

        private static bool hasSecret;
        private static GameObject nearestSecret;
        private static Vector3 nearestSecretPoint;
        private static float nearestSecretDist;
        private static int activeSecretCount;

        private static bool hasKeyTarget;
        private static Vector3 keyTargetPoint;
        private static float keyTargetDist;
        private static string keyTargetLabel = "";
        private static string keyTargetKind = "";
        private static string keyTargetDebugName = "";
        private static int keyPickupCount;
        private static int keyRedCount;
        private static int keyBlueCount;
        private static int keyYellowCount;
        private static int lockedButtonCount;
        private static int heldLockCount;
        private static bool heldRed;
        private static bool heldBlue;
        private static bool heldYellow;
        private static bool selectionFound;

        // 关卡级顺序计划：秘密按出生点距离排序后固定队列依次指引；钥匙按“拿钥匙 -> 开对应门 -> 下一把钥匙”推进。
        private static bool levelSpawnSet;
        private static Vector3 levelSpawnPoint;
        private static bool secretPlanInitialized;
        private static readonly List<GameObject> secretQueue = new List<GameObject>(16);
        private static bool keyPlanInitialized;
        private static char[] keyPlanColors = new char[0];
        private static int keyPlanIndex;
        private static GameObject keyStagePickup;
        private static ButtonScript keyStageLock;
        private static int secretTotalCount;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        public static void Initialize(ManualLogSource log, ConfigFile config)
        {
            logger = log;

            cfgEnabled = config.Bind("General", "Enabled", true, "启动时是否显示指引标记。游戏内按 ToggleKey 切换。");
            cfgShowEnemies = config.Bind("General", "ShowEnemies", true, "指引距离最近的存活敌人（EnemyTag / ScarecrowSpawnerTag）。");
            cfgShowSecrets = config.Bind("General", "ShowSecrets", true, "按关卡固定顺序依次指引尚未发现的秘密地点：当前秘密发现后才跳到下一个，不按距离来回切换。");
            cfgShowKeys = config.Bind("General", "ShowKeys", true, "按本关钥匙-门顺序逐阶段指引：先捡当前颜色的钥匙，持有后指引该颜色对应的下一扇锁着的门，开门后再推进到下一把钥匙。");
            cfgShowDistance = config.Bind("General", "ShowDistance", true, "在标记文字中显示距离（米）。");
            cfgShowSummary = config.Bind("General", "ShowSummary", true, "在画面左上角显示三类目标的当前摘要条。");
            cfgMarkerScale = config.Bind("General", "MarkerScale", 1.0f, "标记与摘要条整体缩放倍率，范围 0.5 ~ 2.0。");
            cfgToggleKey = config.Bind("General", "ToggleKey", KeyCode.F8, "切换指引显示/隐藏的按键（Unity KeyCode 名称：F1-F12、A-Z、Alpha0-9、Space、Tab 等）。");
            cfgVerboseLog = config.Bind("Diagnostics", "VerboseLog", false, "每 2 秒把扫描计数与最近目标写入 BepInEx 日志，排错用。");

            visible = cfgEnabled.Value;
            resourcesReady = false;
            inGame = false;
            currentPlayer = null;
            ResetLevelPlans();
        }

        public static void Tick()
        {
            if (logger == null || cfgEnabled == null)
            {
                return;
            }

            UpdateToggle();

            if (currentPlayer == null)
            {
                currentPlayer = GameObject.Find("Player");
                if (currentPlayer == null)
                {
                    GoInactive();
                    return;
                }
                cachedMenu = null;
                ResetLevelPlans();
            }

            PlayerHealthManagement health = currentPlayer.GetComponent<PlayerHealthManagement>();
            if (health == null || health.iamdead)
            {
                GoInactive();
                return;
            }

            if (Time.timeScale <= 0.0001f)
            {
                GoInactive();
                return;
            }

            if (cachedMenu == null)
            {
                GameObject menuObject = GameObject.Find("DasMenu");
                if (menuObject != null)
                {
                    cachedMenu = menuObject.GetComponent<InGameMenuScript>();
                }
            }
            if (cachedMenu != null && cachedMenu.isPaused)
            {
                GoInactive();
                return;
            }

            inGame = true;
            if (!visible)
            {
                return;
            }

            string sceneName = SceneManager.GetActiveScene().name;
            if (sceneName != currentSceneName)
            {
                currentSceneName = sceneName;
                ResetLevelPlans();
                ClearTargets();
                nextScanTime = 0f;
            }

            if (Time.unscaledTime >= nextScanTime)
            {
                nextScanTime = Time.unscaledTime + 0.2f;
                try
                {
                    Scan(currentPlayer);
                }
                catch (Exception e)
                {
                    ClearTargets();
                    if (logger != null && Time.unscaledTime - lastErrorLogTime >= 5f)
                    {
                        lastErrorLogTime = Time.unscaledTime;
                        logger.LogError("DuskGuide scan error: " + e);
                    }
                }
            }
        }

        private static void GoInactive()
        {
            inGame = false;
            ClearTargets();
        }

        private static void ResetLevelPlans()
        {
            levelSpawnSet = false;
            levelSpawnPoint = Vector3.zero;
            secretPlanInitialized = false;
            secretQueue.Clear();
            secretTotalCount = 0;
            keyPlanInitialized = false;
            keyPlanColors = new char[0];
            keyPlanIndex = 0;
            keyStagePickup = null;
            keyStageLock = null;
        }

        private static void ClearTargets()
        {
            hasEnemy = false;
            nearestEnemy = null;
            nearestEnemyName = "";
            nearestEnemyBoss = false;
            nearestEnemyIsSpawner = false;
            aliveEnemyCount = 0;
            spawnerEnemyCount = 0;

            hasSecret = false;
            nearestSecret = null;
            activeSecretCount = 0;

            hasKeyTarget = false;
            keyTargetLabel = "";
            keyTargetKind = "";
            keyTargetDebugName = "";
            keyPickupCount = 0;
            keyRedCount = 0;
            keyBlueCount = 0;
            keyYellowCount = 0;
            lockedButtonCount = 0;
            heldLockCount = 0;
            heldRed = false;
            heldBlue = false;
            heldYellow = false;
            selectionFound = false;

            cachedCamera = null;
        }

        private static void UpdateToggle()
        {
            KeyCode key = cfgToggleKey.Value;
            int keyValue = (int)key;
            if (keyValue != cachedToggleKeyValue)
            {
                cachedToggleKeyValue = keyValue;
                cachedToggleVk = KeyCodeToVk(key);
                toggleInitialized = false;
            }
            if (cachedToggleVk == 0)
            {
                return;
            }

            bool down = Application.isFocused && (GetAsyncKeyState(cachedToggleVk) & 0x8000) != 0;
            if (!toggleInitialized)
            {
                toggleInitialized = true;
                toggleKeyWasDown = down;
                return;
            }
            if (down && !toggleKeyWasDown)
            {
                visible = !visible;
                cfgEnabled.Value = visible;
                toastUntil = Time.unscaledTime + 1.2f;
                if (logger != null)
                {
                    logger.LogInfo("DuskGuide " + (visible ? "ON" : "OFF"));
                }
            }
            toggleKeyWasDown = down;
        }

        private static int KeyCodeToVk(KeyCode key)
        {
            int k = (int)key;
            if (k >= (int)KeyCode.A && k <= (int)KeyCode.Z)
            {
                return k;
            }
            if (k >= (int)KeyCode.Alpha0 && k <= (int)KeyCode.Alpha9)
            {
                return k;
            }
            if (k >= (int)KeyCode.F1 && k <= (int)KeyCode.F12)
            {
                return 0x70 + (k - (int)KeyCode.F1);
            }
            switch (key)
            {
                case KeyCode.Space: return 0x20;
                case KeyCode.Tab: return 0x09;
                case KeyCode.Escape: return 0x1B;
                case KeyCode.Return: return 0x0D;
                case KeyCode.LeftShift: return 0xA0;
                case KeyCode.RightShift: return 0xA1;
                case KeyCode.LeftControl: return 0xA2;
                case KeyCode.RightControl: return 0xA3;
                case KeyCode.LeftAlt: return 0xA4;
                case KeyCode.RightAlt: return 0xA5;
                case KeyCode.UpArrow: return 0x26;
                case KeyCode.DownArrow: return 0x28;
                case KeyCode.LeftArrow: return 0x25;
                case KeyCode.RightArrow: return 0x27;
                case KeyCode.Insert: return 0x2D;
                case KeyCode.Home: return 0x24;
                case KeyCode.End: return 0x23;
                case KeyCode.PageUp: return 0x21;
                case KeyCode.PageDown: return 0x22;
            }
            return 0;
        }

        private static void Scan(GameObject player)
        {
            ClearTargets();

            Vector3 playerPoint = GetPlayerPoint(player);
            if (!levelSpawnSet)
            {
                levelSpawnSet = true;
                levelSpawnPoint = playerPoint;
            }
            ScanEnemies(playerPoint);
            ScanSecrets(playerPoint);
            ScanKeys(playerPoint);

            if (cfgVerboseLog.Value && Time.unscaledTime - lastVerboseLogTime >= 2f)
            {
                lastVerboseLogTime = Time.unscaledTime;
                string enemyPart = hasEnemy
                    ? string.Format("nearestEnemy='{0}' dist={1:F1}m boss={2} spawner={3}", nearestEnemyName, nearestEnemyDist, nearestEnemyBoss, nearestEnemyIsSpawner)
                    : "nearestEnemy=none";
                string secretPart = hasSecret
                    ? string.Format("nearestSecret='{0}' dist={1:F1}m", nearestSecret != null ? nearestSecret.name : "?", nearestSecretDist)
                    : "nearestSecret=none";
                string keyPart = hasKeyTarget
                    ? string.Format("keyTarget='{0}' kind={1} dist={2:F1}m", keyTargetLabel, keyTargetKind, keyTargetDist)
                    : "keyTarget=none";
                logger.LogInfo(string.Format("scan scene='{0}' enemies={1} spawners={2} secrets={3} | {4} | {5} | {6} | keys(r/b/y)={7}/{8}/{9} pickups={10} held(r/b/y)={11}/{12}/{13} selection={14} locks={15} heldLocks={16}",
                    currentSceneName, aliveEnemyCount, spawnerEnemyCount, activeSecretCount, enemyPart, secretPart, keyPart,
                    keyRedCount, keyBlueCount, keyYellowCount, keyPickupCount, heldRed, heldBlue, heldYellow, selectionFound, lockedButtonCount, heldLockCount));
            }
        }

        private static Vector3 GetPlayerPoint(GameObject player)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null)
            {
                return player.transform.TransformPoint(cc.center);
            }
            return player.transform.position + Vector3.up * 0.8f;
        }

        private static GameObject[] FindTagged(string tag)
        {
            try
            {
                return GameObject.FindGameObjectsWithTag(tag);
            }
            catch
            {
                return new GameObject[0];
            }
        }

        private static void ScanEnemies(Vector3 playerPoint)
        {
            float best = float.MaxValue;
            ScanEnemyTag(TagEnemy, false, playerPoint, ref best);
            ScanEnemyTag(TagScarecrowSpawner, true, playerPoint, ref best);
        }

        private static void ScanEnemyTag(string tag, bool isSpawner, Vector3 playerPoint, ref float best)
        {
            GameObject[] objects = FindTagged(tag);
            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }

                BasicAIScript ai = go.GetComponent<BasicAIScript>();
                DestructibleObjectScript dest = go.GetComponent<DestructibleObjectScript>();
                if (ai == null)
                {
                    ai = go.GetComponentInParent<BasicAIScript>();
                }
                if (dest == null)
                {
                    dest = go.GetComponentInParent<DestructibleObjectScript>();
                }
                if (ai == null && dest == null)
                {
                    continue;
                }
                if (dest != null && dest.myhealth <= 0f)
                {
                    continue;
                }

                if (isSpawner)
                {
                    spawnerEnemyCount++;
                }
                else
                {
                    aliveEnemyCount++;
                }

                Vector3 point = GetColliderPoint(go, 0.8f);
                float d = Vector3.Distance(playerPoint, point);
                if (d < best)
                {
                    best = d;
                    hasEnemy = true;
                    nearestEnemy = go;
                    nearestEnemyPoint = point;
                    nearestEnemyDist = d;
                    nearestEnemyBoss = (!isSpawner && ai != null && ai.isboss) || (!isSpawner && go.GetComponent<BossAIScript>() != null);
                    nearestEnemyName = go.name;
                    nearestEnemyIsSpawner = isSpawner;
                }
            }
        }

        private static void ScanSecrets(Vector3 playerPoint)
        {
            GameObject[] objects = FindTagged(TagSecret);
            List<GameObject> active = new List<GameObject>(objects.Length);
            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }
                activeSecretCount++;
                if (!(secretPlanInitialized && secretQueue.Contains(go)))
                {
                    active.Add(go);
                }
            }

            if (!secretPlanInitialized)
            {
                secretPlanInitialized = true;
                secretQueue.Clear();
                List<GameObject> initial = new List<GameObject>(active);
                initial.Sort(CompareSecretBySpawnDistance);
                secretQueue.AddRange(initial);
                secretTotalCount = secretQueue.Count;
            }
            else if (active.Count > 0)
            {
                active.Sort(CompareSecretBySpawnDistance);
                secretQueue.AddRange(active);
            }

            // 固定队列：只指引队列中最靠前且仍存活（尚未被发现）的秘密；发现后才跳到下一个。
            for (int i = 0; i < secretQueue.Count; i++)
            {
                GameObject go = secretQueue[i];
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }
                Vector3 point = GetColliderPoint(go, 0.5f);
                hasSecret = true;
                nearestSecret = go;
                nearestSecretPoint = point;
                nearestSecretDist = Vector3.Distance(playerPoint, point);
                break;
            }
        }

        private static int CompareSecretBySpawnDistance(GameObject a, GameObject b)
        {
            float da = Vector3.Distance(levelSpawnPoint, GetColliderPoint(a, 0.5f));
            float db = Vector3.Distance(levelSpawnPoint, GetColliderPoint(b, 0.5f));
            int cmp = da.CompareTo(db);
            if (cmp != 0)
            {
                return cmp;
            }
            return string.CompareOrdinal(a != null ? a.name : "", b != null ? b.name : "");
        }

        private static void ScanKeys(Vector3 playerPoint)
        {
            SelectionScript selection = null;
            GameObject weaponAnimator = GameObject.Find("WeaponAnimator");
            if (weaponAnimator != null)
            {
                selection = weaponAnimator.GetComponent<SelectionScript>();
            }
            selectionFound = selection != null;
            heldRed = selection != null && selection.haveredkey;
            heldBlue = selection != null && selection.havebluekey;
            heldYellow = selection != null && selection.haveyellowkey;

            CountKeyPickups(TagRedKey, heldRed, ref keyRedCount, ref keyPickupCount);
            CountKeyPickups(TagBlueKey, heldBlue, ref keyBlueCount, ref keyPickupCount);
            CountKeyPickups(TagYellowKey, heldYellow, ref keyYellowCount, ref keyPickupCount);

            if (!keyPlanInitialized)
            {
                keyPlanInitialized = true;
                keyPlanIndex = 0;
                keyPlanColors = GetKeyPlanForKey(currentSceneName);
                keyStagePickup = null;
                keyStageLock = null;
            }

            ButtonScript[] buttons = UnityEngine.Object.FindObjectsOfType<ButtonScript>();
            for (int i = 0; i < buttons.Length; i++)
            {
                ButtonScript b = buttons[i];
                if (b == null || !b.gameObject.activeInHierarchy || b.buttonstate)
                {
                    continue;
                }
                bool needsRed = b.needred;
                bool needsBlue = b.needblue;
                bool needsYellow = b.needyellow;
                if (!needsRed && !needsBlue && !needsYellow)
                {
                    continue;
                }
                lockedButtonCount++;
                if ((!needsRed || heldRed) && (!needsBlue || heldBlue) && (!needsYellow || heldYellow))
                {
                    heldLockCount++;
                }
            }

            if (keyPlanColors == null || keyPlanColors.Length == 0)
            {
                return;
            }

            int guard = 0;
            while (keyPlanIndex < keyPlanColors.Length && guard++ < 16)
            {
                char color = keyPlanColors[keyPlanIndex];
                bool held = IsColorHeld(color, heldRed, heldBlue, heldYellow);

                if (!held)
                {
                    GameObject pickup = ResolveStagePickup(color, playerPoint);
                    if (pickup == null)
                    {
                        // 该颜色已经没有可拾取钥匙卡（且玩家未持有）：跳过此阶段，避免卡死在空目标。
                        AdvanceKeyStage();
                        continue;
                    }
                    Vector3 point = GetColliderPoint(pickup, 0.4f);
                    hasKeyTarget = true;
                    keyTargetPoint = point;
                    keyTargetDist = Vector3.Distance(playerPoint, point);
                    keyTargetLabel = ColorLabel(color) + "钥匙";
                    keyTargetKind = "pickup";
                    keyTargetDebugName = "stage " + (keyPlanIndex + 1) + "/" + keyPlanColors.Length + " " + pickup.name;
                    return;
                }

                ButtonScript chosen = ResolveStageLock(color, playerPoint, buttons);
                if (chosen == null)
                {
                    // 该颜色对应的门已全部打开或当前无法开启：推进到下一把钥匙。
                    AdvanceKeyStage();
                    continue;
                }
                Vector3 lockPoint = GetColliderPoint(chosen.gameObject, 0.8f);
                hasKeyTarget = true;
                keyTargetPoint = lockPoint;
                keyTargetDist = Vector3.Distance(playerPoint, lockPoint);
                keyTargetLabel = LockLabel(chosen);
                keyTargetKind = "lock";
                keyTargetDebugName = "stage " + (keyPlanIndex + 1) + "/" + keyPlanColors.Length + " " + chosen.name;
                return;
            }
        }

        private static void AdvanceKeyStage()
        {
            keyPlanIndex++;
            keyStagePickup = null;
            keyStageLock = null;
        }

        private static bool IsColorHeld(char color, bool heldRed, bool heldBlue, bool heldYellow)
        {
            if (color == 'R') return heldRed;
            if (color == 'B') return heldBlue;
            return heldYellow;
        }

        private static string ColorLabel(char color)
        {
            if (color == 'R') return "红";
            if (color == 'B') return "蓝";
            return "黄";
        }

        private static string TagForColor(char color)
        {
            if (color == 'R') return TagRedKey;
            if (color == 'B') return TagBlueKey;
            return TagYellowKey;
        }

        private static void CountKeyPickups(string tag, bool held, ref int colorCount, ref int pickupCount)
        {
            if (held)
            {
                return;
            }
            GameObject[] objects = FindTagged(tag);
            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }
                colorCount++;
                pickupCount++;
            }
        }

        private static GameObject ResolveStagePickup(char color, Vector3 playerPoint)
        {
            if (keyStagePickup != null && keyStagePickup.activeInHierarchy)
            {
                return keyStagePickup;
            }
            keyStagePickup = FindNearestPickup(color, playerPoint);
            return keyStagePickup;
        }

        private static GameObject FindNearestPickup(char color, Vector3 from)
        {
            GameObject[] objects = FindTagged(TagForColor(color));
            GameObject best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }
                Vector3 point = GetColliderPoint(go, 0.4f);
                float d = Vector3.Distance(from, point);
                if (best == null || d < bestDist)
                {
                    best = go;
                    bestDist = d;
                }
            }
            return best;
        }

        private static ButtonScript ResolveStageLock(char color, Vector3 playerPoint, ButtonScript[] buttons)
        {
            if (keyStageLock != null && IsUsableLock(keyStageLock, color))
            {
                return keyStageLock;
            }

            // 选门规则：优先选离下一把待拿钥匙最近的同色锁，让指引沿着关卡推进方向走；没有下一把钥匙时选离玩家最近的同色锁。
            Vector3 referencePoint = playerPoint;
            for (int j = keyPlanIndex + 1; j < keyPlanColors.Length; j++)
            {
                char nextColor = keyPlanColors[j];
                if (IsColorHeld(nextColor, heldRed, heldBlue, heldYellow))
                {
                    continue;
                }
                GameObject nextPickup = FindNearestPickup(nextColor, playerPoint);
                if (nextPickup != null)
                {
                    referencePoint = GetColliderPoint(nextPickup, 0.4f);
                    break;
                }
            }

            ButtonScript best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < buttons.Length; i++)
            {
                ButtonScript b = buttons[i];
                if (!IsUsableLock(b, color))
                {
                    continue;
                }
                Vector3 point = GetColliderPoint(b.gameObject, 0.8f);
                float d = Vector3.Distance(referencePoint, point);
                if (best == null || d < bestDist)
                {
                    best = b;
                    bestDist = d;
                }
            }
            keyStageLock = best;
            return best;
        }

        private static bool IsUsableLock(ButtonScript b, char color)
        {
            if (b == null || !b.gameObject.activeInHierarchy || b.buttonstate)
            {
                return false;
            }
            bool needsRed = b.needred;
            bool needsBlue = b.needblue;
            bool needsYellow = b.needyellow;
            bool hasColor = color == 'R' ? needsRed : (color == 'B' ? needsBlue : needsYellow);
            if (!hasColor)
            {
                return false;
            }
            return (!needsRed || heldRed) && (!needsBlue || heldBlue) && (!needsYellow || heldYellow);
        }

        private static string LockLabel(ButtonScript b)
        {
            bool needsRed = b.needred;
            bool needsBlue = b.needblue;
            bool needsYellow = b.needyellow;
            if (needsRed && !needsBlue && !needsYellow) return "红锁";
            if (needsBlue && !needsRed && !needsYellow) return "蓝锁";
            if (needsYellow && !needsRed && !needsBlue) return "黄锁";
            return "钥匙锁";
        }

        private static char[] GetKeyPlanForKey(string scene)
        {
            // 按各关卡实际推进顺序排列的钥匙颜色顺序：每拿到一把钥匙，就指引同色锁，开门后推进到下一把钥匙。
            switch (scene)
            {
                case "E1M2": return new char[] { 'R' };
                case "E1M3": return new char[] { 'R', 'B', 'Y' };
                case "E1M4": return new char[] { 'Y', 'B' };
                case "E1M5": return new char[] { 'R', 'Y' };
                case "E1M5AndAHalf": return new char[] { 'Y', 'R' };
                case "E1M6-2": return new char[] { 'B', 'R' };
                case "E1M7": return new char[] { 'B', 'R', 'Y' };
                case "E1M8": return new char[] { 'Y', 'R', 'B' };
                case "E2M1": return new char[] { 'B', 'Y', 'R' };
                case "E2M2": return new char[] { 'Y', 'R', 'B' };
                case "E2M3": return new char[] { 'Y', 'B', 'R' };
                case "E2M4": return new char[] { 'R', 'B', 'Y' };
                case "E2M5": return new char[] { 'Y', 'R', 'B' };
                case "E2M6": return new char[] { 'R', 'Y', 'B' };
                case "E2M7": return new char[] { 'B', 'Y' };
                case "E2M8": return new char[] { 'Y', 'B', 'R' };
                case "E2M9": return new char[] { 'Y', 'B', 'R' };
                case "E3M1": return new char[] { 'B', 'R' };
                case "E3M3": return new char[] { 'R', 'Y' };
                case "E3M4": return new char[] { 'Y', 'R', 'B' };
                case "E3M5": return new char[] { 'R' };
                case "E3M6": return new char[] { 'R', 'B' };
                case "E3M7": return new char[] { 'R', 'B', 'Y' };
                case "E3M8": return new char[] { 'R', 'Y' };
            }

            // 未列出场景的兜底：按离出生点最近的钥匙卡颜色排序；已持有的颜色也纳入。
            char[] all = new char[] { 'R', 'B', 'Y' };
            System.Collections.Generic.List<char> result = new System.Collections.Generic.List<char>(3);
            System.Collections.Generic.List<float> distances = new System.Collections.Generic.List<float>(3);
            for (int i = 0; i < all.Length; i++)
            {
                char c = all[i];
                GameObject pickup = FindNearestPickup(c, levelSpawnPoint);
                if (pickup == null && !IsColorHeld(c, heldRed, heldBlue, heldYellow))
                {
                    continue;
                }
                float d = pickup != null ? Vector3.Distance(levelSpawnPoint, GetColliderPoint(pickup, 0.4f)) : 0f;
                int at = result.Count;
                for (int j = 0; j < distances.Count; j++)
                {
                    if (d < distances[j])
                    {
                        at = j;
                        break;
                    }
                }
                result.Insert(at, c);
                distances.Insert(at, d);
            }
            return result.ToArray();
        }

        private static Vector3 GetColliderPoint(GameObject go, float fallbackHeight)
        {
            if (go != null)
            {
                Collider c = go.GetComponent<Collider>();
                if (c != null && c.enabled)
                {
                    return c.bounds.center;
                }
                Collider[] cols = go.GetComponentsInChildren<Collider>();
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null && cols[i].enabled)
                    {
                        return cols[i].bounds.center;
                    }
                }
                return go.transform.position + Vector3.up * fallbackHeight;
            }
            return Vector3.zero;
        }

        private static Camera GetCamera(GameObject player)
        {
            if (cachedCamera != null && cachedCamera.enabled && cachedCamera.gameObject.activeInHierarchy)
            {
                return cachedCamera;
            }
            cachedCamera = null;

            if (player != null)
            {
                Transform t = player.transform.Find("MainCamera");
                if (t != null)
                {
                    Camera c = t.GetComponent<Camera>();
                    if (c != null && c.enabled && c.gameObject.activeInHierarchy)
                    {
                        cachedCamera = c;
                    }
                }
            }
            if (cachedCamera == null)
            {
                GameObject mc = GameObject.Find("MainCamera");
                if (mc != null)
                {
                    Camera c = mc.GetComponent<Camera>();
                    if (c != null && c.enabled && c.gameObject.activeInHierarchy)
                    {
                        cachedCamera = c;
                    }
                }
            }
            if (cachedCamera == null)
            {
                cachedCamera = Camera.main;
            }
            return cachedCamera;
        }

        private static float GetGuiScaleFactor()
        {
            float dpi = Screen.dpi;
            if (dpi > 1f)
            {
                float factor = 96f / dpi;
                if (factor > 0.35f && factor < 2.5f)
                {
                    return factor;
                }
            }
            return 1f;
        }

        private static float GetGuiWidth()
        {
            return Screen.width * GetGuiScaleFactor();
        }

        private static float GetGuiHeight()
        {
            return Screen.height * GetGuiScaleFactor();
        }

        private static float GetUiScale()
        {
            float baseScale = Mathf.Clamp(GetGuiHeight() / 1080f, 0.72f, 2.6f);
            return baseScale * Mathf.Clamp(cfgMarkerScale.Value, 0.5f, 2.0f);
        }

        private static void EnsureResources()
        {
            if (resourcesReady && pixel != null && arrowTex != null)
            {
                return;
            }
            resourcesReady = true;

            pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            pixel.SetPixel(0, 0, Color.white);
            pixel.Apply();
            pixel.hideFlags = HideFlags.HideAndDontSave;

            arrowTex = BuildArrowTexture();
            arrowTex.hideFlags = HideFlags.HideAndDontSave;

            try
            {
                uiFont = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "SimHei", "Arial" }, 24);
            }
            catch
            {
                uiFont = null;
            }
            styleFontSize = -1;
        }

        private static Texture2D BuildArrowTexture()
        {
            const int n = 64;
            Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Color[] px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                float ny = (y + 0.5f) / n;
                for (int x = 0; x < n; x++)
                {
                    float nx = Mathf.Abs((x + 0.5f) / n - 0.5f) * 2f;
                    bool shape = false;
                    if (ny >= 0.30f && ny <= 0.96f)
                    {
                        float halfWidth = (0.96f - ny) / 0.66f * 0.40f;
                        shape = nx <= halfWidth;
                    }
                    if (ny >= 0.14f && ny <= 0.34f)
                    {
                        shape = shape || nx <= 0.11f;
                    }
                    px[y * n + x] = shape ? Color.white : new Color(0f, 0f, 0f, 0f);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static void EnsureStyle(float scale)
        {
            int fontSize = Mathf.Max(12, Mathf.RoundToInt(20f * scale));
            if (labelStyle != null && styleFontSize == fontSize)
            {
                return;
            }
            styleFontSize = fontSize;

            labelStyle = new GUIStyle(GUI.skin.label);
            labelStyle.alignment = TextAnchor.MiddleCenter;
            labelStyle.fontSize = fontSize;
            labelStyle.fontStyle = FontStyle.Bold;
            labelStyle.wordWrap = false;
            labelStyle.clipping = TextClipping.Overflow;
            labelStyle.normal.textColor = Color.white;
            if (uiFont != null)
            {
                labelStyle.font = uiFont;
            }

            summaryStyle = new GUIStyle(labelStyle);
            summaryStyle.alignment = TextAnchor.MiddleLeft;
            summaryStyle.fontStyle = FontStyle.Bold;
            summaryStyle.normal.textColor = Color.white;
        }

        public static void DrawOnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }
            if (logger == null || cfgEnabled == null)
            {
                return;
            }

            EnsureResources();
            float scale = GetUiScale();
            EnsureStyle(scale);

            if (Time.unscaledTime < toastUntil)
            {
                string toast = visible ? "雷达：开" : "雷达：关";
                Color toastColor = visible ? AccentCyan : new Color(1f, 0.55f, 0.55f);
                DrawLabelCentered(new Vector2(GetGuiWidth() * 0.5f, GetGuiHeight() - 82f * scale), 260f * scale, 40f * scale, toast, toastColor, scale);
            }

            if (!visible || !inGame)
            {
                return;
            }

            placedLabels.Clear();
            if (cfgShowSummary.Value)
            {
                Rect summaryRect = DrawSummary(scale);
                if (summaryRect.width > 0f)
                {
                    placedLabels.Add(summaryRect);
                }
            }

            if (!hasEnemy && !hasSecret && !hasKeyTarget)
            {
                return;
            }

            Camera cam = GetCamera(currentPlayer);
            if (cam == null)
            {
                return;
            }

            if (cfgShowEnemies.Value && hasEnemy)
            {
                string enemyLabel = nearestEnemyBoss ? "BOSS" : "敌人";
                if (cfgShowDistance.Value)
                {
                    enemyLabel += " " + FormatDistance(nearestEnemyDist);
                }
                Rect r = DrawMarker(cam, nearestEnemyPoint, enemyLabel, EnemyColor, scale, placedLabels);
                placedLabels.Add(r);
            }

            if (cfgShowSecrets.Value && hasSecret)
            {
                string secretLabel = "秘密";
                if (cfgShowDistance.Value)
                {
                    secretLabel += " " + FormatDistance(nearestSecretDist);
                }
                Rect r = DrawMarker(cam, nearestSecretPoint, secretLabel, SecretColor, scale, placedLabels);
                placedLabels.Add(r);
            }

            if (cfgShowKeys.Value && hasKeyTarget)
            {
                string keyLabel = keyTargetLabel;
                if (cfgShowDistance.Value)
                {
                    keyLabel += " " + FormatDistance(keyTargetDist);
                }
                Rect r = DrawMarker(cam, keyTargetPoint, keyLabel, KeyColor, scale, placedLabels);
                placedLabels.Add(r);
            }
        }

        private static string FormatDistance(float meters)
        {
            if (meters < 10f)
            {
                return meters.ToString("F1") + "m";
            }
            return Mathf.RoundToInt(meters) + "m";
        }

        private static Rect DrawSummary(float scale)
        {
            int count = 0;

            if (cfgShowEnemies.Value)
            {
                if (hasEnemy)
                {
                    string t = nearestEnemyBoss ? "BOSS" : "敌人";
                    if (cfgShowDistance.Value)
                    {
                        t += " " + FormatDistance(nearestEnemyDist);
                    }
                    summaryTexts[count] = t;
                    summaryColors[count] = EnemyColor;
                    summaryActive[count] = true;
                }
                else
                {
                    summaryTexts[count] = "敌人 —";
                    summaryColors[count] = EnemyColor;
                    summaryActive[count] = false;
                }
                count++;
            }

            if (cfgShowSecrets.Value)
            {
                if (hasSecret)
                {
                    string t = "秘密";
                    if (cfgShowDistance.Value)
                    {
                        t += " " + FormatDistance(nearestSecretDist);
                    }
                    summaryTexts[count] = t;
                    summaryColors[count] = SecretColor;
                    summaryActive[count] = true;
                }
                else
                {
                    summaryTexts[count] = "秘密 —";
                    summaryColors[count] = SecretColor;
                    summaryActive[count] = false;
                }
                count++;
            }

            if (cfgShowKeys.Value)
            {
                if (hasKeyTarget)
                {
                    string t = keyTargetLabel;
                    if (cfgShowDistance.Value)
                    {
                        t += " " + FormatDistance(keyTargetDist);
                    }
                    summaryTexts[count] = t;
                    summaryColors[count] = KeyColor;
                    summaryActive[count] = true;
                }
                else
                {
                    summaryTexts[count] = "钥匙 —";
                    summaryColors[count] = KeyColor;
                    summaryActive[count] = false;
                }
                count++;
            }

            if (count == 0)
            {
                return new Rect(0f, 0f, 0f, 0f);
            }

            float pad = 12f * scale;
            float chipPad = 9f * scale;
            float square = 10f * scale;
            float squareGap = 7f * scale;
            float h = 34f * scale;
            float totalWidth = pad * 2f;
            for (int i = 0; i < count; i++)
            {
                summaryWidths[i] = chipPad + square + squareGap + EstimateTextWidth(summaryTexts[i], scale) + chipPad;
                totalWidth += summaryWidths[i];
            }

            Rect bar = new Rect(18f * scale, 16f * scale, totalWidth, h);
            DrawRect(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), new Color(0f, 0f, 0f, 0.6f));
            DrawRect(bar, new Color(0.02f, 0.02f, 0.03f, 0.8f));
            DrawRect(new Rect(bar.x, bar.y, bar.width, 2f * scale), new Color(AccentCyan.r, AccentCyan.g, AccentCyan.b, 0.75f));

            float x = bar.x + pad;
            for (int i = 0; i < count; i++)
            {
                float w = summaryWidths[i];
                Color c = summaryColors[i];
                bool active = summaryActive[i];
                float sqX = x + chipPad;
                float sqY = bar.y + (h - square) * 0.5f;
                DrawRect(new Rect(sqX - 1f, sqY - 1f, square + 2f, square + 2f), new Color(0f, 0f, 0f, 0.8f));
                DrawRect(new Rect(sqX, sqY, square, square), active ? c : new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, 0.85f));

                summaryStyle.normal.textColor = active ? Color.Lerp(c, Color.white, 0.25f) : DimTextColor;
                Color oldColor = GUI.color;
                GUI.color = Color.white;
                GUI.Label(new Rect(sqX + square + squareGap, bar.y, w - chipPad * 2f - square - squareGap + 2f * scale, h), summaryTexts[i], summaryStyle);
                GUI.color = oldColor;
                x += w;
            }

            return bar;
        }

        private static Rect DrawMarker(Camera cam, Vector3 worldPoint, string label, Color color, float scale, List<Rect> placedLabels)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldPoint);
            bool behind = vp.z <= 0.01f;
            if (behind)
            {
                vp.x = 1f - vp.x;
                vp.y = 1f - vp.y;
            }

            float w = GetGuiWidth();
            float h = GetGuiHeight();
            float margin = 52f * scale;
            bool onScreen = !behind
                && vp.x >= 0.03f && vp.x <= 0.97f
                && vp.y >= 0.05f && vp.y <= 0.95f;

            float screenX = vp.x * w;
            float screenY = (1f - vp.y) * h;
            if (onScreen && (screenX < margin || screenX > w - margin || screenY < margin || screenY > h - margin))
            {
                onScreen = false;
            }

            if (onScreen)
            {
                Vector2 p = new Vector2(screenX, screenY);
                DrawDiamond(p, 11f * scale, color);

                float labelW = Mathf.Max(132f * scale, EstimateLabelWidth(label, scale));
                float labelH = 32f * scale;
                Vector2 labelCenter = new Vector2(p.x, p.y + 28f * scale);
                Rect labelRect = BuildLabelRect(labelCenter, labelW, labelH);
                labelRect = AvoidOverlap(labelRect, placedLabels, w, h);
                labelRect = ClampLabelRect(new Vector2(labelRect.center.x, labelRect.center.y), labelW, labelH, w, h);
                DrawLabelCentered(new Vector2(labelRect.center.x, labelRect.center.y), labelW, labelH, label, color, scale);
                return labelRect;
            }

            float dx = (vp.x - 0.5f) * w;
            float dy = -(vp.y - 0.5f) * h;
            if (dx * dx + dy * dy < 0.0001f)
            {
                dx = 0f;
                dy = 1f;
            }
            Vector2 dir = new Vector2(dx, dy).normalized;

            float halfW = w * 0.5f - margin;
            float halfH = h * 0.5f - margin;
            float t = float.PositiveInfinity;
            if (Mathf.Abs(dir.x) > 0.0001f)
            {
                t = Mathf.Min(t, halfW / Mathf.Abs(dir.x));
            }
            if (Mathf.Abs(dir.y) > 0.0001f)
            {
                t = Mathf.Min(t, halfH / Mathf.Abs(dir.y));
            }
            if (float.IsInfinity(t))
            {
                t = 0f;
            }

            Vector2 edge = new Vector2(w * 0.5f + dir.x * t, h * 0.5f + dir.y * t);
            float angle = Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
            float arrowSize = 38f * scale;

            float offLabelW = Mathf.Max(136f * scale, EstimateLabelWidth(label, scale));
            float offLabelH = 32f * scale;
            float push = arrowSize * 0.5f + 8f * scale
                + Mathf.Abs(dir.x) * offLabelW * 0.5f
                + Mathf.Abs(dir.y) * offLabelH * 0.5f;
            Vector2 labelPos = edge - dir * push;
            Rect offLabelRect = ClampLabelRect(labelPos, offLabelW, offLabelH, w, h);
            offLabelRect = AvoidOverlap(offLabelRect, placedLabels, w, h);
            offLabelRect = ClampLabelRect(new Vector2(offLabelRect.center.x, offLabelRect.center.y), offLabelW, offLabelH, w, h);

            DrawLabelCentered(new Vector2(offLabelRect.center.x, offLabelRect.center.y), offLabelW, offLabelH, label, color, scale);
            DrawArrow(edge, arrowSize, color, angle);
            return offLabelRect;
        }

        private static Rect BuildLabelRect(Vector2 center, float width, float height)
        {
            return new Rect(center.x - width * 0.5f, center.y - height * 0.5f, width, height);
        }

        private static Rect ClampLabelRect(Vector2 center, float width, float height, float screenW, float screenH)
        {
            center.x = Mathf.Clamp(center.x, width * 0.5f + 6f, screenW - width * 0.5f - 6f);
            center.y = Mathf.Clamp(center.y, height * 0.5f + 6f, screenH - height * 0.5f - 6f);
            return BuildLabelRect(center, width, height);
        }

        private static Rect AvoidOverlap(Rect rect, List<Rect> placed, float screenW, float screenH)
        {
            if (placed == null || placed.Count == 0)
            {
                return rect;
            }
            float gap = 4f;
            for (int pass = 0; pass < 10; pass++)
            {
                Rect hit = default(Rect);
                bool found = false;
                for (int i = 0; i < placed.Count; i++)
                {
                    if (rect.Overlaps(placed[i]))
                    {
                        hit = placed[i];
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    return rect;
                }
                float downY = hit.yMax + gap;
                if (downY + rect.height <= screenH - 6f)
                {
                    rect.y = downY;
                    continue;
                }
                float upY = hit.yMin - gap - rect.height;
                if (upY >= 6f)
                {
                    rect.y = upY;
                    continue;
                }
                return rect;
            }
            return rect;
        }

        private static float EstimateTextWidth(string text, float scale)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0f;
            }
            if (labelStyle != null)
            {
                Vector2 size = labelStyle.CalcSize(new GUIContent(text));
                float fontSize = Mathf.Max(12f, labelStyle.fontSize);
                float perChar = 0f;
                for (int i = 0; i < text.Length; i++)
                {
                    char ch = text[i];
                    if (ch > 0x2E80)
                    {
                        perChar += fontSize * 1.08f;
                    }
                    else if (ch == ' ')
                    {
                        perChar += fontSize * 0.36f;
                    }
                    else
                    {
                        perChar += fontSize * 0.66f;
                    }
                }
                return Mathf.Max(size.x * 1.2f, perChar * 0.95f);
            }
            return text.Length * 14f * scale;
        }

        private static float EstimateLabelWidth(string text, float scale)
        {
            return EstimateTextWidth(text, scale) + 44f * scale;
        }

        private static void DrawRect(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, pixel);
            GUI.color = old;
        }

        private static void DrawDiamond(Vector2 center, float radius, Color color)
        {
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            float outer = radius * 1.52f;
            DrawRect(new Rect(center.x - outer * 0.5f, center.y - outer * 0.5f, outer, outer), new Color(0f, 0f, 0f, 0.78f));
            float inner = radius * 1.12f;
            DrawRect(new Rect(center.x - inner * 0.5f, center.y - inner * 0.5f, inner, inner), color);
            GUI.matrix = old;
        }

        private static void DrawArrow(Vector2 center, float size, Color color, float angle)
        {
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, center);
            Color oldColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            float shadow = size * 1.24f;
            GUI.DrawTexture(new Rect(center.x - shadow * 0.5f, center.y - shadow * 0.5f, shadow, shadow), arrowTex);
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), arrowTex);
            GUI.color = oldColor;
            GUI.matrix = old;
        }

        private static void DrawLabelCentered(Vector2 center, float width, float height, string text, Color accent, float scale)
        {
            Rect rect = new Rect(center.x - width * 0.5f, center.y - height * 0.5f, width, height);
            DrawRect(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), new Color(0f, 0f, 0f, 0.55f));
            DrawRect(rect, new Color(0.02f, 0.02f, 0.03f, 0.78f));
            DrawRect(new Rect(rect.x, rect.y, 4f * scale, rect.height), accent);

            Color old = GUI.color;
            GUI.color = Color.white;
            labelStyle.normal.textColor = Color.Lerp(accent, Color.white, 0.28f);
            GUI.Label(rect, text, labelStyle);
            GUI.color = old;
        }
    }
}