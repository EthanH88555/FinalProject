using UnityEngine;

/// <summary>On-screen speedometer and turn-signal arrows for the delivery scooter.</summary>
public class MotorcycleHUD : MonoBehaviour
{
    [SerializeField] MotorcycleController bike;
    [SerializeField] TurnSignals signals;
    [SerializeField] TMPro.TMP_Text speedText;
    [SerializeField] UnityEngine.UI.Image leftArrow;
    [SerializeField] UnityEngine.UI.Image rightArrow;
    [SerializeField] Color arrowOn = new Color(0.25f, 1f, 0.35f, 1f);
    [SerializeField] Color arrowOff = new Color(0.25f, 0.4f, 0.28f, 0.35f);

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

        if (signals != null)
        {
            bool lit = signals.LampLit;
            if (leftArrow != null) leftArrow.color = lit && signals.Active == TurnSignals.Side.Left ? arrowOn : arrowOff;
            if (rightArrow != null) rightArrow.color = lit && signals.Active == TurnSignals.Side.Right ? arrowOn : arrowOff;
        }
    }
}
