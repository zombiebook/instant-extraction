using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace InstantExtract
{
    /// <summary>
    /// 즉시 탈출 모드 - 특정 키를 누르면 탈출구역 없이 바로 탈출 가능
    /// Duckov 모딩 프레임워크 사용
    /// </summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        // 즉시 탈출 키 (기본: F5)
        private static readonly KeyCode ExtractKey = KeyCode.F5;

        // 디버그 키 - LevelManager 메서드 목록 출력 (F6)
        private static readonly KeyCode DebugKey = KeyCode.F6;

        // 탈출 쿨다운 (연타 방지)
        private float lastExtractTime = -999f;
        private const float ExtractCooldown = 3f;

        // 탈출 진행 중 여부
        private bool isExtracting = false;

        // 탈출 카운트다운 (초)
        private const float ExtractCountdown = 5f;
        private float extractStartTime = 0f;

        // 상태 메시지
        private string statusMessage = "";
        private float statusMessageTime = 0f;

        // === 캐싱: 리플렉션 결과를 한 번만 조회 ===
        private bool _cacheInitialized = false;
#pragma warning disable CS8625
        private Type _levelManagerType = null;
        private PropertyInfo _lmInstanceProp = null;
        private PropertyInfo _lmIsBaseLevelProp = null;
#pragma warning restore CS8625

        // GUI 스타일 캐싱 (매 프레임 new 방지)
#pragma warning disable CS8625
        private GUIStyle _countdownStyle = null;
        private GUIStyle _subStyle = null;
        private GUIStyle _statusStyle = null;
        private GUIStyle _hintStyle = null;
#pragma warning restore CS8625

        // 베이스 레벨 캐시 (0.5초마다 갱신)
        private bool _cachedIsBaseLevel = false;
        private float _lastBaseLevelCheckTime = -999f;
        private const float BaseLevelCheckInterval = 0.5f;

        private void Awake()
        {
            Debug.Log("[InstantExtract] Mod loaded!");
            Debug.Log("[InstantExtract] F5 = 즉시 탈출 | F6 = 디버그 (LevelManager 분석)");
        }

        private void OnEnable()
        {
            Debug.Log("[InstantExtract] Enabled");
        }

        private void OnDisable()
        {
            Debug.Log("[InstantExtract] Disabled");
        }

        /// <summary>
        /// 리플렉션 캐시 초기화 (한 번만 실행)
        /// </summary>
        private void InitCache()
        {
            if (_cacheInitialized) return;
            _cacheInitialized = true;

            _levelManagerType = FindType("LevelManager");
            if (_levelManagerType != null)
            {
                _lmInstanceProp = _levelManagerType.GetProperty("Instance",
                    BindingFlags.Public | BindingFlags.Static);
                _lmIsBaseLevelProp = _levelManagerType.GetProperty("IsBaseLevel",
                    BindingFlags.Public | BindingFlags.Instance);
            }

            Debug.Log($"[InstantExtract] Cache initialized. LevelManager found: {_levelManagerType != null}");
        }

        private void Update()
        {
            // 캐시 초기화
            if (!_cacheInitialized) InitCache();

            CharacterMainControl player = CharacterMainControl.Main;
            if (player == null || player.Health == null || player.Health.IsDead)
            {
                isExtracting = false;
                return;
            }

            // 베이스 레벨 체크 (0.5초마다만)
            if (Time.time - _lastBaseLevelCheckTime > BaseLevelCheckInterval)
            {
                _cachedIsBaseLevel = CheckIsBaseLevel();
                _lastBaseLevelCheckTime = Time.time;
            }

            if (_cachedIsBaseLevel)
            {
                isExtracting = false;
                return;
            }

            // 디버그: LevelManager 분석
            if (Input.GetKeyDown(DebugKey))
            {
                AnalyzeLevelManager();
            }

            // 즉시 탈출 시작/취소
            if (Input.GetKeyDown(ExtractKey))
            {
                if (isExtracting)
                {
                    isExtracting = false;
                    ShowStatus("탈출 취소됨");
                    Debug.Log("[InstantExtract] 탈출 취소");
                }
                else
                {
                    if (Time.time - lastExtractTime < ExtractCooldown)
                    {
                        ShowStatus("쿨다운 중...");
                        return;
                    }

                    isExtracting = true;
                    extractStartTime = Time.time;
                    Debug.Log("[InstantExtract] 탈출 카운트다운 시작 (5초)");
                }
            }

            // 탈출 카운트다운 처리
            if (isExtracting)
            {
                float elapsed = Time.time - extractStartTime;
                if (elapsed >= ExtractCountdown)
                {
                    isExtracting = false;
                    lastExtractTime = Time.time;
                    ExecuteExtraction(player);
                }
            }
        }

        /// <summary>
        /// 베이스 레벨인지 확인 (캐싱된 리플렉션 사용)
        /// </summary>
        private bool CheckIsBaseLevel()
        {
            try
            {
                if (_levelManagerType == null || _lmInstanceProp == null || _lmIsBaseLevelProp == null)
                    return false;

                object instance = _lmInstanceProp.GetValue(null);
                if (instance == null) return false;

                return (bool)_lmIsBaseLevelProp.GetValue(instance);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 탈출 실행 - 여러 방법을 시도
        /// </summary>
        private void ExecuteExtraction(CharacterMainControl player)
        {
            Debug.Log("[InstantExtract] === 탈출 실행 시작 ===");

            if (TryLevelManagerExtract())
            {
                ShowStatus("탈출 성공!");
                return;
            }

            if (TryLoadBaseScene())
            {
                ShowStatus("탈출 성공!");
                return;
            }

            if (TryTeleportToExtraction(player))
            {
                ShowStatus("탈출 지점으로 이동!");
                return;
            }

            ShowStatus("탈출 실패 - F6으로 디버그");
            Debug.LogWarning("[InstantExtract] 모든 탈출 방법 실패");
        }

        /// <summary>
        /// 방법 1: LevelManager의 메서드를 통한 탈출
        /// </summary>
        private bool TryLevelManagerExtract()
        {
            try
            {
                if (_levelManagerType == null || _lmInstanceProp == null)
                {
                    Debug.Log("[InstantExtract] LevelManager 캐시 없음");
                    return false;
                }

                object lmInstance = _lmInstanceProp.GetValue(null);
                if (lmInstance == null)
                {
                    Debug.Log("[InstantExtract] LevelManager.Instance == null");
                    return false;
                }

                string[] extractMethodNames = new string[]
                {
                    "Evacuate", "Extract", "ExitLevel", "LeaveLevel",
                    "GoToBase", "ReturnToBase", "LoadBase", "EndRaid",
                    "FinishLevel", "CompleteLevel", "ExitRaid",
                    "GoHome", "Leave", "Exit", "Escape",
                    "LoadBaseLevel", "TransitionToBase",
                    "CharacterEvacuate", "PlayerEvacuate",
                    "EvacuatePlayer", "ExtractPlayer"
                };

                foreach (string methodName in extractMethodNames)
                {
                    MethodInfo method = _levelManagerType.GetMethod(methodName,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (method != null)
                    {
                        ParameterInfo[] parameters = method.GetParameters();
                        Debug.Log($"[InstantExtract] 발견: {methodName}({parameters.Length} params)");

                        try
                        {
                            if (parameters.Length == 0)
                            {
                                method.Invoke(lmInstance, null);
                                Debug.Log($"[InstantExtract] ✓ {methodName}() 호출 성공!");
                                return true;
                            }
                            else if (parameters.Length == 1 && parameters[0].ParameterType == typeof(bool))
                            {
                                method.Invoke(lmInstance, new object[] { true });
                                Debug.Log($"[InstantExtract] ✓ {methodName}(true) 호출 성공!");
                                return true;
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning($"[InstantExtract] {methodName} 호출 실패: {ex.Message}");
                        }
                    }
                }

                // 정적 메서드도 시도
                foreach (string methodName in extractMethodNames)
                {
                    MethodInfo method = _levelManagerType.GetMethod(methodName,
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (method != null)
                    {
                        ParameterInfo[] parameters = method.GetParameters();
                        try
                        {
                            if (parameters.Length == 0)
                            {
                                method.Invoke(null, null);
                                Debug.Log($"[InstantExtract] ✓ static {methodName}() 호출 성공!");
                                return true;
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning($"[InstantExtract] static {methodName} 호출 실패: {ex.Message}");
                        }
                    }
                }

                Debug.Log("[InstantExtract] LevelManager에서 탈출 메서드를 찾지 못함");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[InstantExtract] TryLevelManagerExtract 예외: {ex}");
                return false;
            }
        }

        /// <summary>
        /// 방법 2: UnityEngine.SceneManagement으로 Base 씬 직접 로드
        /// </summary>
        private bool TryLoadBaseScene()
        {
            try
            {
                Type sceneManagerType = Type.GetType(
                    "UnityEngine.SceneManagement.SceneManager, UnityEngine.CoreModule");
                if (sceneManagerType == null)
                {
                    sceneManagerType = Type.GetType(
                        "UnityEngine.SceneManagement.SceneManager, UnityEngine");
                }

                if (sceneManagerType == null)
                {
                    Debug.Log("[InstantExtract] SceneManager 타입을 찾을 수 없음");
                    return false;
                }

                MethodInfo loadSceneMethod = sceneManagerType.GetMethod("LoadScene",
                    new Type[] { typeof(string) });
                if (loadSceneMethod != null)
                {
                    loadSceneMethod.Invoke(null, new object[] { "Base" });
                    Debug.Log("[InstantExtract] ✓ SceneManager.LoadScene(\"Base\") 호출 성공!");
                    return true;
                }

                Debug.Log("[InstantExtract] LoadScene 메서드를 찾을 수 없음");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[InstantExtract] TryLoadBaseScene 예외: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 방법 3: 맵에서 탈출 지점 찾아서 텔레포트
        /// </summary>
        private bool TryTeleportToExtraction(CharacterMainControl player)
        {
            try
            {
                string[] searchNames = new string[]
                {
                    "extraction", "extract", "exit", "evacuate", "evac",
                    "exfilpoint", "exitpoint", "extractionzone", "escapezone"
                };

                GameObject[] allObjects = UnityEngine.Object.FindObjectsOfType<GameObject>();
                foreach (GameObject obj in allObjects)
                {
                    if (obj == null) continue;

                    string objName = obj.name.ToLower();
                    foreach (string searchName in searchNames)
                    {
                        if (objName.Contains(searchName))
                        {
                            Debug.Log($"[InstantExtract] 탈출 오브젝트 발견: {obj.name} at {obj.transform.position}");
                            player.transform.position = obj.transform.position;
                            ShowStatus($"탈출 지점으로 이동: {obj.name}");
                            return true;
                        }
                    }
                }

                Debug.Log("[InstantExtract] 탈출 지점을 찾을 수 없음");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[InstantExtract] TryTeleportToExtraction 예외: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// LevelManager의 모든 메서드/프로퍼티를 분석하여 로그에 출력
        /// </summary>
        private void AnalyzeLevelManager()
        {
            Debug.Log("[InstantExtract] === LevelManager 분석 시작 ===");

            if (_levelManagerType == null)
            {
                Debug.LogError("[InstantExtract] LevelManager 타입을 찾을 수 없음!");
                ShowStatus("LevelManager를 찾을 수 없음");
                return;
            }

            Debug.Log("[InstantExtract] --- Properties ---");
            PropertyInfo[] properties = _levelManagerType.GetProperties(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (PropertyInfo prop in properties)
            {
                string staticStr = prop.GetGetMethod(true)?.IsStatic == true ? "static " : "";
                Debug.Log($"[InstantExtract]   {staticStr}{prop.PropertyType.Name} {prop.Name}");
            }

            Debug.Log("[InstantExtract] --- Methods ---");
            MethodInfo[] methods = _levelManagerType.GetMethods(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (MethodInfo method in methods)
            {
                if (method.Name.StartsWith("get_") || method.Name.StartsWith("set_"))
                    continue;
                if (method.DeclaringType == typeof(object) || method.DeclaringType == typeof(MonoBehaviour))
                    continue;

                string staticStr = method.IsStatic ? "static " : "";
                ParameterInfo[] parameters = method.GetParameters();
                string paramStr = "";
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (i > 0) paramStr += ", ";
                    paramStr += $"{parameters[i].ParameterType.Name} {parameters[i].Name}";
                }
                Debug.Log($"[InstantExtract]   {staticStr}{method.ReturnType.Name} {method.Name}({paramStr})");
            }

            Debug.Log("[InstantExtract] --- Events ---");
            EventInfo[] events = _levelManagerType.GetEvents(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (EventInfo evt in events)
            {
                Debug.Log($"[InstantExtract]   event {evt.EventHandlerType.Name} {evt.Name}");
            }

            Debug.Log("[InstantExtract] --- Fields ---");
            FieldInfo[] fields = _levelManagerType.GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (FieldInfo field in fields)
            {
                string staticStr = field.IsStatic ? "static " : "";
                Debug.Log($"[InstantExtract]   {staticStr}{field.FieldType.Name} {field.Name}");
            }

            // 씬의 탈출 관련 오브젝트 검색
            Debug.Log("[InstantExtract] --- Scene Objects (extraction related) ---");
            GameObject[] allObjects = UnityEngine.Object.FindObjectsOfType<GameObject>();
            foreach (GameObject obj in allObjects)
            {
                if (obj == null) continue;
                string name = obj.name.ToLower();
                if (name.Contains("extract") || name.Contains("exit") ||
                    name.Contains("evac") || name.Contains("escape") ||
                    name.Contains("exfil") || name.Contains("leave"))
                {
                    Debug.Log($"[InstantExtract]   GameObject: {obj.name} at {obj.transform.position}");
                    Component[] components = obj.GetComponents<Component>();
                    foreach (Component comp in components)
                    {
                        if (comp != null)
                            Debug.Log($"[InstantExtract]     Component: {comp.GetType().FullName}");
                    }
                }
            }

            ShowStatus("디버그 완료 - Player.log 확인");
            Debug.Log("[InstantExtract] === 분석 완료 ===");
        }

        /// <summary>
        /// 타입 이름으로 타입 찾기 (모든 어셈블리 검색) - Awake 시 한 번만 호출됨
        /// </summary>
#pragma warning disable CS8603
        private static Type FindType(string typeName)
#pragma warning restore CS8603
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type[] types = assembly.GetTypes();
                    foreach (Type t in types)
                    {
                        if (t.Name == typeName)
                            return t;
                    }
                }
                catch { }
            }
            return null;
        }

        private void ShowStatus(string message)
        {
            statusMessage = message;
            statusMessageTime = Time.time;

            try
            {
                CharacterMainControl.Main?.PopText(message, -1f);
            }
            catch { }
        }

        /// <summary>
        /// GUI - 스타일 캐싱으로 GC 부하 제거
        /// </summary>
        private void OnGUI()
        {
            // 탈출 카운트다운 UI
            if (isExtracting)
            {
                float elapsed = Time.time - extractStartTime;
                float remaining = ExtractCountdown - elapsed;

                float boxWidth = 300f;
                float boxHeight = 80f;
                float boxX = (Screen.width - boxWidth) / 2f;
                float boxY = Screen.height * 0.2f;

                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                GUI.Box(new Rect(boxX, boxY, boxWidth, boxHeight), "");
                GUI.color = Color.white;

                // 스타일 캐싱
                if (_countdownStyle == null)
                {
                    _countdownStyle = new GUIStyle(GUI.skin.label);
                    _countdownStyle.fontSize = 24;
                    _countdownStyle.fontStyle = FontStyle.Bold;
                    _countdownStyle.alignment = TextAnchor.MiddleCenter;
                    _countdownStyle.normal.textColor = Color.yellow;
                }
                if (_subStyle == null)
                {
                    _subStyle = new GUIStyle(GUI.skin.label);
                    _subStyle.fontSize = 14;
                    _subStyle.alignment = TextAnchor.MiddleCenter;
                    _subStyle.normal.textColor = Color.gray;
                }

                string countdownText = $"탈출 중... {remaining:F1}s";
                GUI.Label(new Rect(boxX, boxY + 5, boxWidth, 40), countdownText, _countdownStyle);
                GUI.Label(new Rect(boxX, boxY + 45, boxWidth, 30), "(F5로 취소)", _subStyle);
            }

            // 상태 메시지 (3초간 표시)
            if (!string.IsNullOrEmpty(statusMessage) && Time.time - statusMessageTime < 3f)
            {
                if (_statusStyle == null)
                {
                    _statusStyle = new GUIStyle(GUI.skin.label);
                    _statusStyle.fontSize = 18;
                    _statusStyle.alignment = TextAnchor.MiddleCenter;
                    _statusStyle.normal.textColor = Color.green;
                }

                float msgWidth = 400f;
                float msgX = (Screen.width - msgWidth) / 2f;
                float msgY = Screen.height * 0.35f;

                GUI.Label(new Rect(msgX, msgY, msgWidth, 30), statusMessage, _statusStyle);
            }

            // 단축키 안내 (캐싱된 베이스 레벨 체크 사용)
            if (!_cachedIsBaseLevel && LevelManager.LevelInited)
            {
                if (_hintStyle == null)
                {
                    _hintStyle = new GUIStyle(GUI.skin.label);
                    _hintStyle.fontSize = 12;
                    _hintStyle.normal.textColor = new Color(1f, 1f, 1f, 0.5f);
                }

                GUI.Label(new Rect(10, Screen.height - 30, 300, 25),
                    "[F5] 즉시 탈출", _hintStyle);
            }
        }
    }
}
