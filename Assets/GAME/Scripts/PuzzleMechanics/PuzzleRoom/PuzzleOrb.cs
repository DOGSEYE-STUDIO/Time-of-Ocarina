using System;
using UnityEngine;

public class PuzzleOrb : AFrisbeeInteractable
{
    [Header("Visual")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Sprite offSprite;
    [SerializeField] private Sprite onSprite;

    public event Action<PuzzleOrb> OnHit;

    public bool IsActive { get; private set; }

    private void Awake()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        SetOrbActive(false);
    }

    public override void OnFrisbeeHit()
    {
        OnHit?.Invoke(this);
    }

    public void SetOrbActive(bool active)
    {
        IsActive = active;

        if (spriteRenderer != null)
            spriteRenderer.sprite = active ? onSprite : offSprite;
    }
}
