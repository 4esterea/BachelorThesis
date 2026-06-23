using UnityEngine;

[System.Serializable]
public class Item
{
    public string itemName;
    public Sprite icon;
    public GameObject prefab;
    
    public Item(string name, Sprite icon, GameObject prefab)
    {
        this.itemName = name;
        this.icon = icon;
        this.prefab = prefab;
    }
}
