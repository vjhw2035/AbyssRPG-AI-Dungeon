using System;
using UnityEngine;

// 포탈 오브젝트에 붙인다. 포탈이 켜질 때마다 한 번 알린다 (골렘 층 석문 연출이 받는다).
// 포탈을 켜는 쪽(DungeonEntityPlacer)은 고치지 않고, 켜진 사실만 전달한다.
public class PortalOpenedRelay : MonoBehaviour
{
    public event Action<PortalOpenedRelay> Opened;

    private void OnEnable()
    {
        Opened?.Invoke(this);
    }
}
