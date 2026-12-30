using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Показывает параметры скафандра и корабля, задания и навигационные метки у краёв экрана.</summary>
    [RequireComponent(typeof(FirstFlight))]
    [DefaultExecutionOrder(100)]
    public sealed class FlightHud : MonoBehaviour
    {
        private FirstFlight _flight;
        private HudCanvas _canvas;
        private HudLayer _panels, _overlay;
        private HudStyle _body, _large, _alarm, _center, _small, _right, _objective;
        // Поля над и под текстом задания, под которые подобрана высота его плашки.
        private const float TextPadding = 7;
        private const float ObjectivesPeriod = 0.2f;
        private const float RangePeriod = 0.2f;
        private readonly List<(string text, float height)> _objectives = new();
        private float _nextObjectives;
        private readonly Dictionary<(string label, bool active), (string text, float width)> _markers = new();
        private readonly NumberLabel _credits = new("", "N0"), _load = new("%");
        private readonly NumberLabel _air = new("%"), _power = new("%"), _hull = new("%");
        private readonly NumberLabel _stationRange = new(" м", period: RangePeriod),
            _carrierRange = new(" м", period: RangePeriod), _targetRange = new(" м", period: RangePeriod);
        private readonly MeasuredLabel _action = new(), _notice = new(), _pickup = new(), _hover = new();
        private readonly MeasuredLabel _stationName = new(), _carrierName = new(), _targetName = new();
        private readonly NumberLabel _impactTime = new(" с"), _impactRange = new(" м", period: RangePeriod);
        private readonly MeasuredLabel _impactName = new();
        private readonly List<Rect> _beacons = new();
        private static readonly Color Ink = new(0.026f, 0.04f, 0.071f, 0.91f);
        private static readonly Color Mint = new(0.48f, 0.95f, 0.82f);
        private static readonly Color Ice = new(0.49f, 0.79f, 1f);
        private static readonly Color Amber = new(1f, 0.74f, 0.47f);
        private static readonly Color Red = new(1f, 0.43f, 0.38f);
        private static readonly Color Dim = new(0.69f, 0.76f, 0.85f);
        private static readonly Color Track = new(0.19f, 0.26f, 0.34f, 0.95f);

        private void Awake()
        {
            _flight = GetComponent<FirstFlight>();
            _canvas = new HudCanvas(transform) { Visible = false };
            _panels = _canvas.AddLayer("Панели");
            _overlay = _canvas.AddLayer("Метки и подсказки");
            _body = new HudStyle(InterfaceFont.Regular, 14, TextAnchor.MiddleLeft);
            _large = new HudStyle(InterfaceFont.Bold, 24, TextAnchor.MiddleLeft);
            _alarm = new HudStyle(InterfaceFont.Bold, 19, TextAnchor.MiddleCenter);
            _center = new HudStyle(InterfaceFont.Regular, 14, TextAnchor.MiddleCenter);
            _small = new HudStyle(InterfaceFont.Regular, 12, TextAnchor.MiddleLeft);
            _right = new HudStyle(InterfaceFont.Regular, 12, TextAnchor.MiddleRight);
            _objective = new HudStyle(InterfaceFont.Regular, 12, TextAnchor.MiddleLeft, true);
        }

        private void OnDisable() => _canvas.Visible = false;

        // Метки привязаны к миру, поэтому HUD обновляется после того, как FirstFlight сдвинул камеру.
        private void LateUpdate()
        {
            bool visible = !_flight.MenuOpen && !_flight.Port.IsOpen;
            _canvas.Visible = visible;
            if (!visible) return;

            float scale = HudCanvas.Scale;
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Sortie cargo = _flight.Cargo;

            _panels.Begin();
            DrawWallet(cargo);
            DrawTelemetry(cargo, width);
            DrawJobs();
            _panels.End();

            _overlay.Begin();
            _beacons.Clear();
            var bounds = Rect.MinMaxRect(78, 123, width - 78, height - 79);
            EdgeBeacon(_flight.StationBeacon, "Станция", _stationRange, _stationName, Mint, bounds, width, height);
            if (_flight.CarrierBeacon is Vector2 carrier) EdgeBeacon(carrier, "Корабль", _carrierRange, _carrierName, Ice, bounds, width, height);
            if (_flight.RecoveryBeacon is Vector2 recovery) EdgeBeacon(recovery, "Приёмка", _targetRange, _targetName, Amber, bounds, width, height);
            else if (_flight.Contract.Reinforced && _flight.SampleBeacon is Vector2 sample)
                EdgeBeacon(sample, "К-17", _targetRange, _targetName, Amber, bounds, width, height);
            else if (_flight.CampaignBeacon is { } target)
                EdgeBeacon(target.point, target.title, _targetRange, _targetName, Ice, bounds, width, height);
            else if (_flight.CrystalBeacon is Vector2 crystal)
                EdgeBeacon(crystal, "Кристаллоид", _targetRange, _targetName, Ice, bounds, width, height);
            if (_flight.ImpactAlarm)
            {
                Color tint = _flight.ImpactDangerous ? Red : Amber;
                EdgeBeacon(_flight.ImpactPoint, "Угроза", _impactRange, _impactName, tint, bounds, width, height);
                DrawAlarm(tint, width);
            }
            DrawInteractionLabels(width, height, scale);
            DrawPrompt(width, height);
            DrawPointer(cargo, width, height, scale);
            _overlay.End();
        }

        private void DrawWallet(Sortie cargo)
        {
            _panels.Fill(new Rect(18, 18, 179, 54), Ink);
            _panels.Text(new Rect(31, 21, 147, 15), "КРЕДИТЫ", Dim, _small);
            _panels.Text(new Rect(31, 34, 148, 32), _credits.Text(cargo.Credits), Mint, _large);
            if (cargo.OnBoard && !_flight.InsideCarrier) return;
            int load = Mathf.RoundToInt(cargo.PackCount * 100f / cargo.PackSize);
            _panels.Fill(new Rect(18, 73, 179, 27), Ink);
            _panels.Text(new Rect(31, 75, 123, 21), "Загруженность", Dim, _small);
            _panels.Text(new Rect(118, 75, 65, 21), _load.Text(load), load >= 100 ? Amber : Color.white, _right);
        }

        private void DrawTelemetry(Sortie cargo, float width)
        {
            float x = width - 224;
            _panels.Fill(new Rect(x, 18, 206, cargo.OnBoard ? 103 : 76), Ink);
            Bar(x + 13, 25, "Кислород", _flight.HasAir ? 100 : _flight.Oxygen, _air, Ice, _flight.HasAir);
            Bar(x + 13, 52, cargo.OnBoard ? "Топливо" : "Энергия", cargo.OnBoard ? _flight.Fuel : cargo.Charge, _power, Mint);
            if (cargo.OnBoard) Bar(x + 13, 79, "Корпус", _flight.Hull, _hull, Ice);
        }

        private void DrawJobs()
        {
            float y = 110;
            _panels.Fill(new Rect(18, y, 246, 26), Ink);
            _panels.Fill(new Rect(18, y, 2, 26), Mint);
            _panels.Text(new Rect(31, y + 1, 180, 22), "ЗАДАНИЯ", Color.white, _small);
            _panels.Text(new Rect(207, y + 1, 44, 22), "J", Mint, _right);
            y += 27;
            RefreshObjectives();
            foreach (var (job, rowHeight) in _objectives)
            {
                _panels.Fill(new Rect(18, y, 246, rowHeight), Ink);
                _panels.Fill(new Rect(31, y + 10, 4, 4), Mint);
                _panels.Text(new Rect(42, y, 208, rowHeight), job, Dim, _objective);
                y += rowHeight + 1;
            }
        }

        private void RefreshObjectives()
        {
            if (Time.unscaledTime < _nextObjectives) return;
            _nextObjectives = Time.unscaledTime + ObjectivesPeriod;
            int count = 0;
            foreach (string job in _flight.HudObjectives())
            {
                if (count == _objectives.Count) _objectives.Add(default);
                if (_objectives[count].text != job)
                    _objectives[count] = (job, Mathf.Max(23, Mathf.CeilToInt(_canvas.Height(job, _objective, 208) + TextPadding) + 4));
                count++;
            }
            _objectives.RemoveRange(count, _objectives.Count - count);
        }

        private void DrawAlarm(Color tint, float width)
        {
            bool dangerous = _flight.ImpactDangerous;
            string advice = !_flight.InsideCarrier ? "Пробел · Тормоз" :
                dangerous ? "Сядьте за штурвал и тормозите" : "Удар слабый, корпус выдержит";
            var panel = new Rect((width - 296) * 0.5f, 18, 296, 54);
            _overlay.Fill(panel, Ink);
            _overlay.Fill(new Rect(panel.x, panel.y, panel.width, 2), tint);
            _overlay.Text(new Rect(panel.x + 8, panel.y + 4, panel.width - 16, 27),
                _impactTime.Text(Mathf.CeilToInt(_flight.ImpactSeconds), dangerous ? "Столкновение через" : "Касание через"), tint, _alarm);
            _overlay.Text(new Rect(panel.x + 8, panel.y + 29, panel.width - 16, 21), advice, Color.white, _center);
        }

        private void DrawPrompt(float width, float height)
        {
            string hint = _flight.NearbyAction;
            if (hint != null) Prompt(hint, _action, width, height - 44, Dim, true);
            if (_flight.Notice != null) Prompt(_flight.Notice, _notice, width, height - 75, Amber, true);
            if (_flight.PickupLabel != null) Prompt(_flight.PickupLabel, _pickup, width, height - 53, Mint, false);
        }

        private void Prompt(string label, MeasuredLabel measured, float width, float y, Color tint, bool right)
        {
            float size = Mathf.Clamp(measured.Width(_canvas, label, _small) + 25f, 86, width - 40);
            float x = right ? width - size - 18 : (width - size) * 0.5f;
            _overlay.Fill(new Rect(x, y, size, 24), Ink);
            _overlay.Fill(new Rect(x, y, 2, 24), tint);
            _overlay.Text(new Rect(x + 10, y, size - 19, 23), label, tint, _small);
        }

        private void DrawPointer(Sortie cargo, float width, float height, float scale)
        {
            Vector2 pointer = new(Input.mousePosition.x / scale, height - Input.mousePosition.y / scale);
            if (!cargo.OnBoard && !_flight.InsideStation && !_flight.Climbing) Reticle(pointer, scale);
            if (_flight.HoverLabel == null) return;
            float size = Mathf.Clamp(_hover.Width(_canvas, _flight.HoverLabel, _body) + 25, 82, 260);
            float x = pointer.x + size + 23 <= width ? pointer.x + 16 : pointer.x - size - 16;
            x = Mathf.Clamp(x, 8, width - size - 8);
            float y = Mathf.Clamp(pointer.y + 14, 8, height - 32);
            _overlay.Fill(new Rect(x, y, size, 25), Ink);
            _overlay.Text(new Rect(x + 9, y + 1, size - 15, 23), _flight.HoverLabel, Color.white, _body);
        }

        private void DrawInteractionLabels(float width, float height, float scale)
        {
            if (_flight.InsideCarrier)
            {
                CarrierLabel(CarrierInterior.Spot.RearHatch, "Задний люк");
                CarrierLabel(CarrierInterior.Spot.Hold, "Трюм");
                CarrierLabel(CarrierInterior.Spot.Helm, "Штурвал");
                CarrierLabel(CarrierInterior.Spot.FrontHatch, "Передний люк");
            }
            else if (_flight.InsideStation)
            {
                Marker(_flight.StationLadder, "Лестница к выходу", _flight.AtInteriorLadder);
                Marker(_flight.StationConsole, "Продажа и контракты", _flight.CanUseStationConsole);
            }
            else if (!_flight.Cargo.OnBoard)
            {
                Marker(_flight.StationDoor, "Вход на станцию", _flight.NearStationDoor);
                Hatch(CarrierInterior.Hatch.Front, "Передний люк");
                Hatch(CarrierInterior.Hatch.Rear, "Задний люк");
            }

            void CarrierLabel(CarrierInterior.Spot spot, string caption) =>
                Marker(_flight.CarrierMarker(spot), caption, _flight.ActiveCarrierSpot == spot);

            void Hatch(CarrierInterior.Hatch hatch, string caption)
            {
                Vector2 marker = _flight.CarrierHatch(hatch);
                if ((marker - _flight.Pilot.position).sqrMagnitude <= 49f)
                    Marker(marker, caption, _flight.ActiveHatch(hatch));
            }

            void Marker(Vector2 world, string label, bool active)
            {
                Vector3 marker = _flight.MarkerScreenPoint(world);
                Vector2 point = new(marker.x / scale, height - marker.y / scale);
                if (marker.z < 0 || point.x < 12 || point.x > width - 12 || point.y < 15 || point.y > height - 45) return;
                if (!_markers.TryGetValue((label, active), out var marked))
                {
                    marked.text = active ? (label == "Лестница к выходу" ? "W/S · " : "F · ") + label : label;
                    marked.width = _canvas.Width(marked.text, _center);
                    _markers.Add((label, active), marked);
                }
                float labelWidth = Mathf.Clamp(marked.width + 17, 90, width - 24);
                float x = Mathf.Clamp(point.x - labelWidth * 0.5f, 12, width - 12 - labelWidth);
                float minY = x < 250 ? 190 : 106;
                float y = Mathf.Clamp(point.y - 36, minY, height - 90);
                Color markerColor = active ? Mint : Ice;
                _overlay.Fill(new Rect(x, y, labelWidth, 24), Ink);
                _overlay.Fill(new Rect(x, y, 2, 24), markerColor);
                _overlay.Fill(new Rect(point.x - 2, point.y - 2, 4, 4), markerColor);
                _overlay.Text(new Rect(x + 5, y, labelWidth - 9, 24), marked.text, active ? Color.white : Dim, _center);
            }
        }

        private void Bar(float x, float y, string name, float percentage, NumberLabel value, Color tint, bool infinite = false)
        {
            if (percentage <= 25) tint = Amber;
            _panels.Text(new Rect(x, y, 120, 18), name, Dim, _small);
            // В шрифте HUD нет знака бесконечности, а запасных шрифтов в браузере нет. Лежащая восьмёрка есть всегда.
            if (infinite) _panels.Text(new Rect(x + 164, y, 18, 18), "8", tint, _center, 90);
            else _panels.Text(new Rect(x + 127, y, 53, 18), value.Text(Mathf.RoundToInt(percentage)), tint, _right);
            _panels.Fill(new Rect(x, y + 19, 180, 3), Track);
            _panels.Fill(new Rect(x, y + 19, Mathf.Round(180 * Mathf.Clamp01(percentage / 100)), 3), tint);
        }

        private void EdgeBeacon(Vector2 world, string name, NumberLabel range, MeasuredLabel measured, Color tint, Rect bounds, float width, float height)
        {
            Vector3 view = _flight.BeaconViewport(world);
            if (view.x > 0.04f && view.x < 0.96f && view.y > 0.06f && view.y < 0.94f) return;
            var origin = new Vector2(width * 0.5f, height * 0.5f);
            Vector2 ray = new Vector2(view.x * width, (1 - view.y) * height) - origin;
            float x = ray.x >= 0 ? bounds.xMax - origin.x : origin.x - bounds.xMin;
            float y = ray.y >= 0 ? bounds.yMax - origin.y : origin.y - bounds.yMin;
            Vector2 point = origin + ray * Mathf.Min(x / Mathf.Max(0.001f, Mathf.Abs(ray.x)),
                y / Mathf.Max(0.001f, Mathf.Abs(ray.y)));
            int distance = Mathf.RoundToInt(Vector2.Distance(world, _flight.Pilot.position));
            string label = range.Text(distance, name);
            float size = Mathf.Max(118, measured.Width(_canvas, label, _small) + 34);
            var marker = new Rect(Mathf.Clamp(point.x - size * 0.5f, 19, width - 19 - size), point.y - 12, size, 25);
            // Сдвигаем метку от угла к середине экрана, пока она не встанет на свободное место.
            float shift = marker.y < height * 0.5f ? 28 : -28;
            for (int i = 0; i < _beacons.Count; i++)
            {
                if (!_beacons[i].Overlaps(marker)) continue;
                marker.y = _beacons[i].y + shift;
                i = -1;
            }
            _beacons.Add(marker);
            _overlay.Fill(marker, Ink);
            _overlay.Text(new Rect(marker.x + 4, marker.center.y - 11, 16, 22), "›", tint, _center, Mathf.Atan2(ray.y, ray.x) * Mathf.Rad2Deg);
            _overlay.Text(new Rect(marker.x + 24, marker.y, size - 26, 24), label, tint, _small);
        }

        /// <summary>
        /// Хранит надпись с числом и собирает новую строку только при смене числа или названия.
        /// Новый текст заново раскладывается по буквам, поэтому для быстрых чисел можно задать наименьший период обновления в секундах.
        /// </summary>
        private sealed class NumberLabel
        {
            private readonly string _unit, _format;
            private readonly float _period;
            private string _name, _text;
            private int _value;
            private float _nextUpdate;

            internal NumberLabel(string unit, string format = "0", float period = 0) => (_unit, _format, _period) = (unit, format, period);

            internal string Text(int value, string name = null)
            {
                if (_text != null && name == _name && (value == _value || Time.unscaledTime < _nextUpdate)) return _text;
                (_value, _name, _nextUpdate) = (value, name, Time.unscaledTime + _period);
                string number = value.ToString(_format) + _unit;
                return _text = name == null ? number : name + " " + number;
            }
        }

        /// <summary>Помнит ширину последней надписи, чтобы не измерять неизменный текст каждый кадр.</summary>
        private sealed class MeasuredLabel
        {
            private string _text;
            private float _width;

            internal float Width(HudCanvas canvas, string text, HudStyle style)
            {
                if (text == _text) return _width;
                _text = text;
                return _width = canvas.Width(text, style);
            }
        }

        private void Reticle(Vector2 p, float scale)
        {
            // Линии заданы целыми пикселями, иначе привязка холста к пикселям делает их толще.
            int pixels = Mathf.Max(1, Mathf.RoundToInt(1.1f * scale));
            float line = pixels / scale;
            float start = (pixels + 1) / 2 / scale;
            _overlay.Fill(new Rect(p.x - 12, p.y - start, 8, line), Mint);
            _overlay.Fill(new Rect(p.x + 4, p.y - start, 8, line), Mint);
            _overlay.Fill(new Rect(p.x - start, p.y - 12, line, 8), Mint);
            _overlay.Fill(new Rect(p.x - start, p.y + 4, line, 8), Mint);
            _overlay.Fill(new Rect(p.x - 1, p.y - 1, 2, 2), Color.white);
        }
    }
}
