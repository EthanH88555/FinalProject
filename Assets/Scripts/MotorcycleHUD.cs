using UnityEngine;

/// <summary>On-screen speedometer for the delivery scooter.</summary>
public class MotorcycleHUD : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;
    [SerializeField] TMPro.TMP_Text speedText;

    int shownSpeed = -1;
    CanvasGroup visibility;

    void Update()
    {
        if(!visibility){visibility=GetComponent<CanvasGroup>();if(!visibility)visibility=gameObject.AddComponent<CanvasGroup>();}
        visibility.alpha=bike&&bike.IsParked?0:1;
        if (bike != null && speedText != null)
        {
            int kmh = Mathf.RoundToInt(Mathf.Abs(bike.SpeedKmh));
            if (kmh != shownSpeed)
            {
                shownSpeed = kmh;
                speedText.SetText("{0}", kmh);
            }
        }
    }
}
