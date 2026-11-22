using UnityEngine;

/// <summary>On-screen speedometer for the delivery scooter.</summary>
public class MotorcycleHUD : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;
    [SerializeField] TMPro.TMP_Text speedText;

    int shownSpeed = -1;

    void Update()
    {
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
