using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

[DisallowMultipleComponent]
public sealed class PlayerVitalsHUD : MonoBehaviour
{
    [SerializeField] private UnityEngine.UI.Image fill;
    [SerializeField] private UnityEngine.UI.Image damageTrail;
    [SerializeField] private UnityEngine.UI.Image accent;
    [SerializeField] private TextMeshProUGUI amount;
    [SerializeField] private TextMeshProUGUI status;
    [SerializeField] private CanvasGroup death;
    [SerializeField] private UnityEngine.UI.Button restart;
    private PlayerVitals owner;
    private GameObject ownedEventSystem;
    private float target = 1f, trailWait, pulse;
    private bool dead;
    private static readonly Color Healthy = new Color32(235, 78, 91, 255);
    private static readonly Color Critical = new Color32(255, 55, 69, 255);

    private void Awake()
    {
        if (fill == null || damageTrail == null || accent == null || amount == null || status == null || death == null || restart == null)
        { Debug.LogError("Player HUD has missing visual references.", this); enabled = false; return; }
        restart.onClick.AddListener(Restart);
        death.alpha = 0f; death.interactable = death.blocksRaycasts = false;
        if (Application.isPlaying && EventSystem.current == null)
        {
            ownedEventSystem = new GameObject("Player HUD EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            ownedEventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
    }

    public void Bind(PlayerVitals value) { owner = value; }
    public void SetHealth(double current, double maximum, bool snap = false)
    {
        float value = maximum > 0 ? Mathf.Clamp01((float)(current / maximum)) : 0f;
        if (value < target) { trailWait = 0.3f; pulse = 1f; }
        else if (value > target) damageTrail.fillAmount = value;
        target = value;
        amount.text = $"{System.Math.Ceiling(System.Math.Max(0, current)):0} <size=18><color=#8F9BAC>/ {System.Math.Ceiling(maximum):0}</color></size>";
        status.text = value <= 0f ? "СИГНАЛ ПОТЕРЯН" : value <= 0.25f ? "КРИТИЧЕСКОЕ" : "СТАБИЛЬНО";
        status.color = value <= 0.25f ? Critical : new Color32(154, 167, 183, 255);
        fill.color = value <= 0.25f ? Critical : Healthy;
        if (snap || value <= 0f) fill.fillAmount = value;
        if (snap) damageTrail.fillAmount = value;
    }

    private void Update() { Step(Time.unscaledDeltaTime); }
    private void Step(float delta)
    {
        fill.fillAmount = Mathf.MoveTowards(fill.fillAmount, target, delta * 3.5f);
        trailWait -= delta;
        if (trailWait <= 0f) damageTrail.fillAmount = Mathf.MoveTowards(damageTrail.fillAmount, target, delta * 0.7f);
        pulse = Mathf.MoveTowards(pulse, 0f, delta * 3f);
        accent.color = Color.Lerp(Healthy, Color.white, pulse * 0.65f);
        if (dead)
        {
            death.alpha = Mathf.MoveTowards(death.alpha, 1f, delta * 3f);
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Restart();
        }
    }

    public void ShowDeath(bool instant = false)
    {
        dead = true; death.interactable = death.blocksRaycasts = true;
        if (instant) death.alpha = 1f;
    }
    private void Restart() { if (owner != null) owner.RestartLevel(); }
    private void OnDestroy()
    {
        if (restart != null) restart.onClick.RemoveListener(Restart);
        if (ownedEventSystem == null) return;
        if (Application.isPlaying) Destroy(ownedEventSystem); else DestroyImmediate(ownedEventSystem);
    }
}
