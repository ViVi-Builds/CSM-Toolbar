using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    // Invisible full-screen layer that takes the next click, then looks at what is under it.
    public class Picker : MonoBehaviour, IPointerClickHandler
    {
        void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            gameObject.AddComponent<GraphicRaycaster>();
            RectTransform cover = Bar.NewRect("Cover", transform);
            cover.anchorMin = Vector2.zero;
            cover.anchorMax = Vector2.one;
            cover.sizeDelta = Vector2.zero;
            cover.gameObject.AddComponent<Image>().color = Color.clear;
        }

        public void OnPointerClick(PointerEventData data)
        {
            gameObject.SetActive(false); // out of the way before looking underneath
            Destroy(gameObject);
            if (data.button != PointerEventData.InputButton.Left) return;
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            GameObject target = null;
            foreach (var hit in hits)
            {
                target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject)
                    ?? ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject);
                if (target != null) break;
            }
            if (target == null) SGModAPI.Notify("No clickable icon there");
            else UnifiedModBar.Instance.Grab(target);
        }
    }
}