using System;
using System.Collections.Generic;
using UnityEngine;
using NetworkRoad = RoadPathfinding.Road;

namespace DawnVisualPack.Unity6
{
    // All calls are from the graphics client's main thread.
    public static class VisualWork
    {
        static readonly List<Aircraft> nearby = new(64);
        static List<Aircraft> source;
        static int frame = -1, count;
        static Vector3 centre;

        public static List<Aircraft> Spray(List<Aircraft> planes, Camera camera) =>
            camera ? Nearby(planes, camera.transform.position) : planes;

        public static List<Aircraft> Dust(List<Aircraft> planes, Vector3 eye, bool enabled) =>
            enabled ? Nearby(planes, eye) : planes;

        // Original distance tests are still performed by each consumer (3.5/5/6 km).
        // A separate camera or an origin shift invalidates the broad phase.
        public static List<Aircraft> Nearby(List<Aircraft> planes, Vector3 eye)
        {
            if (planes == null || planes.Count < 12) return planes;
            int current = Time.frameCount;
            if (frame == current && source == planes && count == planes.Count &&
                (centre - eye).sqrMagnitude < 500f*500f) return nearby;
            nearby.Clear();
            foreach (var plane in planes)
                if (plane && (plane.transform.position - eye).sqrMagnitude <= 7000f*7000f)
                    nearby.Add(plane);
            frame = current;
            centre = eye;
            source = planes;
            count = planes.Count;
            return nearby;
        }

        public static Func<NetworkRoad, Bounds> ReadBounds;
        public static Bounds RoadBounds(NetworkRoad road)
        {
            if (ReadBounds != null) return ReadBounds(road);
            var points = road.points;
            var box = new Bounds(points[0].AsVector3(), Vector3.zero);
            for (int i = 1; i < points.Count; i++) box.Encapsulate(points[i].AsVector3());
            return box;
        }

        static List<NetworkRoad> network;
        static readonly List<NetworkRoad> roads = new();
        static int roadCount;
        static float cx, cz, extent, expiry;

        // Keep the precise segment tests and ordering in WorldDetailPlacement.
        // Cache only the broad phase for a cluster of adjacent 32 m detail cells.
        public static List<NetworkRoad> LocalRoads(List<NetworkRoad> all, GlobalPosition p, float radius)
        {
            if (all == null || all.Count < 32 || all.Count > 8192 || !(radius > 0)) return all;
            float now = Time.unscaledTime;
            if (all == network && all.Count == roadCount && now < expiry &&
                Math.Abs(p.x-cx)+radius < extent && Math.Abs(p.z-cz)+radius < extent) return roads;
            roads.Clear();
            cx = p.x;
            cz = p.z;
            extent = radius + 160f;
            foreach (var road in all)
            {
                if (road?.points == null || road.points.Count < 2) continue;
                var b = RoadBounds(road);
                var min = b.min;
                var max = b.max;
                if (max.x < cx-extent || min.x > cx+extent || max.z < cz-extent || min.z > cz+extent) continue;
                roads.Add(road);
            }
            network = all;
            roadCount = all.Count;
            expiry = now + 1f;
            return roads;
        }

        public static void Reset()
        {
            source = null;
            network = null;
            nearby.Clear();
            roads.Clear();
            frame = -1;
        }

        // Keep the 30 Hz budget for faster airflow, frost and heavier rain.
        public static float PaneInterval(float rain, float speed, float snow, float melt) =>
            rain < .25f && speed < .35f && snow <= 0 && melt <= 0 ? .05f : 1f/30f;

        // The core removes entries after the nearest 40. For dense scenes keep
        // a max heap in the first 40 slots, then sort only that prefix.
        public static void SortHeat(List<(float distance, Unit unit, float heat)> list,
            Comparison<(float distance, Unit unit, float heat)> compare)
        {
            if (list.Count < 96) { list.Sort(compare); return; }
            const int limit = 40;
            for (int i = limit/2-1; i >= 0; --i) Sink(list,i,limit);
            for (int i = limit; i < list.Count; i++)
            {
                if (list[i].distance >= list[0].distance) continue;
                (list[i],list[0]) = (list[0],list[i]);
                Sink(list,0,limit);
            }
            for (int i = limit-1; i > 0; --i)
            {
                (list[i],list[0]) = (list[0],list[i]);
                Sink(list,0,i);
            }
        }

        static void Sink(List<(float distance, Unit unit, float heat)> list, int index, int n)
        {
            var item = list[index];
            for (int child = 2*index+1; child < n; child = 2*index+1)
            {
                if (child+1 < n && list[child+1].distance > list[child].distance) child++;
                if (item.distance >= list[child].distance) break;
                list[index] = list[child];
                index = child;
            }
            list[index] = item;
        }
    }
}
