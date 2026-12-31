namespace Chassis.Vehicles
{
    /// <summary>The gear above the game's speed display, in the same lettering, for the driver of a car with gears.</summary>
    internal static class GearHud
    {
        private static GameUiText _text;
        private static int _gear;
        private static bool _manual;

        internal static void Show(Transmission.Box b)
        {
            bool made = false;
            if (_text == null)
            {
                if (b == null || !Singleton<GameVehicleCanvas>.InstanceExists) return;
                var speed = Singleton<GameVehicleCanvas>.Instance.SpeedText;
                if (speed == null) return;
                _text = UnityEngine.Object.Instantiate(speed, speed.transform.parent);
                _text.name = "Chassis_Gear";
                _text.enableAutoSizing = false;
                _text.enableWordWrapping = false;
                _text.fontSize = speed.fontSize * 0.8f;
                _text.rectTransform.anchoredPosition = speed.rectTransform.anchoredPosition + new Vector2(0f, speed.fontSize);
                made = true;
            }
            if (_text.gameObject.activeSelf != (b != null)) _text.gameObject.SetActive(b != null);
            if (b == null || (!made && b.Gear == _gear && b.Manual == _manual)) return;
            _gear = b.Gear;
            _manual = b.Manual;
            _text.text = Transmission.Text(b);
        }
    }
}
