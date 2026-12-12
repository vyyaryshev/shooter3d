using UnityEngine;
using UnityEngine.UI;

public class HealthIndicator : MonoBehaviour
{
    [SerializeField] private Slider healthBar;

    private void Awake()
    {
        // This component is already on the player: keep its existing Health as the single source.
        if (CompareTag("Player") && !TryGetComponent<PlayerVitals>(out _)) gameObject.AddComponent<PlayerVitals>();
    }

    public void HealthChanged(HealthChangedMessage message)
    {
        if (healthBar == null)
            return;

        if (message.maxHealth <= 0)
        {
            healthBar.value = 0f;
            return;
        }

        healthBar.value = Mathf.Clamp01((float)(message.health / message.maxHealth));
    }
}
