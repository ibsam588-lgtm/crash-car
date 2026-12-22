using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    // Distances are measured along the marked course, even on offset lanes.
    // Gate indices constrain projection so a shortcut cannot fake a checkpoint.
    internal sealed class StreetRaceLine
    {
        private readonly List<Vector3> _points = new();
        private readonly List<float> _distances = new();
        private readonly List<int> _gates = new();
        private readonly List<int> _corners = new();
        public float Length => _distances[^1];

        public StreetRaceLine(ImpactCourse course)
        {
            Add(course.Start);
            _gates.Add(0);
            foreach (var gate in course.Gates)
            {
                foreach (var turn in gate.Turns)
                {
                    Add(turn);
                    _corners.Add(_points.Count - 1);
                }
                Add(gate.Position);
                _gates.Add(_points.Count - 1);
            }
        }

        private void Add(Vector3 position)
        {
            position.y = .035f;
            _distances.Add(_points.Count == 0 ? 0f : Length + Vector3.Distance(_points[^1], position));
            _points.Add(position);
        }

        public float Progress(Vector3 car, int passed)
        {
            car.y = _points[0].y;
            var closest = float.MaxValue;
            var progress = 0f;
            for (var i = _gates[passed]; i < _gates[passed + 1]; i++)
            {
                var direction = (_points[i + 1] - _points[i]).normalized;
                var along = Mathf.Clamp(Vector3.Dot(car - _points[i], direction), 0f, _distances[i + 1] - _distances[i]);
                var error = (car - (_points[i] + along * direction)).sqrMagnitude;
                if (error >= closest) continue;
                closest = error;
                progress = _distances[i] + along;
            }
            return progress;
        }

        // Braking distance rather than a constant speed or a teleport at each turn.
        public float SpeedLimit(float distance, float cruise, float cornerSpeed)
        {
            foreach (var corner in _corners)
            {
                var remaining = _distances[corner] - distance;
                if (remaining < -5f) continue;
                return Mathf.Min(cruise, Mathf.Sqrt(cornerSpeed * cornerSpeed + 22f * Mathf.Max(0f, remaining - 6f)));
            }
            return cruise;
        }

        private Vector3 Point(float distance)
        {
            var next = 1;
            while (next < _points.Count - 1 && distance > _distances[next]) next++;
            return _points[next - 1] + (_points[next] - _points[next - 1]).normalized * (distance - _distances[next - 1]);
        }

        public void Sample(float distance, float lane, out Vector3 point, out Quaternion rotation)
        {
            // Round every turn with a quadratic curve tangent to the approach
            // and departure. Keep the radius larger than the innermost lane so
            // a car on the inside of a tight bend never rolls backwards.
            const float radius = 9f;
            point = Point(distance);
            foreach (var i in _corners)
            {
                var overlap = radius - Mathf.Abs(distance - _distances[i]);
                if (overlap <= 0f) continue;
                var incoming = (_points[i] - _points[i - 1]).normalized;
                var outgoing = (_points[i + 1] - _points[i]).normalized;
                point += (outgoing - incoming) * (overlap * overlap / (4f * radius));
            }
            rotation = Quaternion.LookRotation(Point(distance + radius) - Point(distance - radius));
            point += rotation * Vector3.right * lane;
        }
    }
}
