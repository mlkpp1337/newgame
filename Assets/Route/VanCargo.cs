using System.Collections.Generic;
using UnityEngine;

namespace Route
{
    public sealed class VanCargo:MonoBehaviour
    {
        const string Kit="Ремкомплект";
        readonly List<string> trunk=new(){Kit,"Фонарик"};
        readonly List<string> pack=new();
        public int Count=>trunk.Count;
        public string Inventory=>string.Join(", ",pack);
        public bool UseKit()=>pack.Remove(Kit);
        public string Transfer(bool load)
        {
            var from=load?pack:trunk;
            var to=load?trunk:pack;
            if(from.Count==0 || to.Count>=6)return "Нет предмета или свободного места";
            var item=from[^1]; from.RemoveAt(from.Count-1);to.Add(item);
            return (load?"В багажнике • ":"Взято • ")+item;
        }
    }
}
