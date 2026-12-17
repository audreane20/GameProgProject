using UnityEngine;

// Identifies the actual room, not a hallway or a scene-wide random position.
// Matching IDs on key and Wordle spawn points let the game exclude that room.
public class RoomSpawnPoint : MonoBehaviour
{
    [SerializeField] private string roomId;
    public string RoomId => roomId;

    public void SetRoomId(string id)
    {
        roomId = id;
    }
}
