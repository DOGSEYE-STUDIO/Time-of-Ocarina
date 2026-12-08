using System;
using UnityEngine;

public class PuzzleRoomTrigger : MonoBehaviour
{
    public event Action OnPlayerEntered;

    private bool hasBeenActivated;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (hasBeenActivated)
            return;

        if (!other.CompareTag("Player"))
            return;

        hasBeenActivated = true;
        OnPlayerEntered?.Invoke();
    }
}
