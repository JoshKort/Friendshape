using System.Collections.Generic;
using UnityEngine;

public class PlayerSpawn : MonoBehaviour
{
    public enum Shape
    {
        Circle,
        Square,
        Triangle
    }

    [SerializeField] private Shape shape;

    public Shape ForShape => shape;

    private static readonly List<PlayerSpawn> all = new List<PlayerSpawn>();

    private void OnEnable() => all.Add(this);
    private void OnDisable() => all.Remove(this);


    public static PlayerSpawn Find(int slot)
    {
        foreach (PlayerSpawn spawn in all)
        {
            if ((int)spawn.shape == slot) return spawn;
        }

        return null;
    }
}
