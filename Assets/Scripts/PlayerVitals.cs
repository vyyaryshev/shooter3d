using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(Health))]
public sealed class PlayerVitals : MonoBehaviour
{
    private Health health;
    private PlayerVitalsHUD hud;
    private Rigidbody body;
    private readonly List<Behaviour> controls = new List<Behaviour>();
    public bool IsDead { get; private set; }

    private void Awake()
    {
        health = GetComponent<Health>(); TryGetComponent(out body);
        foreach (var control in GetComponentsInChildren<MonoBehaviour>(true))
            if (control is FirstPersonMovement || control is FirstPersonLook || control is Jump
                || control is FpsWeaponController || control is Shoot || control is PlayerMeleeCombat)
                controls.Add(control);
        var prefab = Resources.Load<PlayerVitalsHUD>("UI/PlayerVitalsHUD");
        if (prefab == null) { Debug.LogError("Missing Resources/UI/PlayerVitalsHUD prefab.", this); return; }
        hud = Instantiate(prefab); hud.name = "Player Vitals HUD";
        hud.Bind(this); hud.SetHealth(health.GetHealth(), health.GetMaxHealth(), true);
    }

    private void Start() { HealthChanged(new HealthChangedMessage(health.GetHealth(), health.GetMaxHealth(), health.GetHealth(), health.GetMaxHealth())); }

    public void HealthChanged(HealthChangedMessage message)
    {
        if (hud != null) hud.SetHealth(message.health, message.maxHealth);
        if (message.health <= 0f && !IsDead) Die();
    }

    private void Die()
    {
        IsDead = true;
        foreach (var control in controls) if (control != null) control.enabled = false;
        if (body != null)
        {
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = true;
        }
        foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        if (hud != null) hud.ShowDeath();
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }

    public void RestartLevel()
    {
        if (!IsDead) return;
        Scene scene = gameObject.scene;
#if UNITY_EDITOR
        if (scene.buildIndex < 0)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        SceneManager.LoadScene(scene.buildIndex);
    }

    private void OnDestroy()
    {
        if (hud == null) return;
        if (Application.isPlaying) Destroy(hud.gameObject); else DestroyImmediate(hud.gameObject);
    }
}
