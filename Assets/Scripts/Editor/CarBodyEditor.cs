using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.Rules.Garage;
using UnityEditor;
using UnityEngine;

namespace Downhill.EditorTools
{
    /// <summary>A body's asset in the Inspector, with what is wrong with it, and its measurements drawn round a selected car.</summary>
    [CustomEditor(typeof(CarBodyData))]
    class CarBodyEditor : Editor
    {
        // BodyShape is plain C#, so its tooltips are here. A heading has no field.
        static readonly (string field, string label, string tip)[] Fields =
        {
            (null, "Metres, from the middle of the car. Up is from the ground, forward is +", null),
            ("frontAxle", "Front axle", "Forward of the middle."),
            ("rearAxle", "Rear axle", "Behind the middle, so below 0."),
            ("wheelSide", "Wheels to each side", "From the middle of the car to the middle of a wheel."),
            ("wheelHeight", "Springs up", "How high the springs are fixed to the body. Lower lifts the car."),
            ("boxes", "Collider boxes", "The first is the body and the second the cabin. More are welcome. y and z are the box's middle."),
            (null, "Ropes", null),
            ("frontHitch", "Front hitch", "Just ahead of the body's box."),
            ("rearHitch", "Rear hitch", "Just behind the body's box, so below 0."),
            ("hitchHeight", "Hitches up", "Both of them."),
            (null, "People", null),
            ("seat", "Seat", "How far forward the driver gets out. Where they sit is a part of the model, in CarParts."),
            ("passengerSeat", "Passenger's seat", "There is one beside the driver's, just as far from the middle."),
            ("eyeLift", "Eyes up", "How much higher the first person view is than the model's eyes."),
            ("grip", "Steering wheel", "From its middle to the driver's hands."),
            (null, "Model", null),
            ("panels", "Loose panels", "Doors and lids that can come loose. Each needs a hinge: see CarParts."),
            ("lampX", "Reversing lamps to each side", "From the middle of the car."),
            ("lampY", "Reversing lamps up", ""),
            ("lampZ", "Reversing lamps", "Just behind the rear panel, so below 0."),
            (null, "Cargo", null),
            ("backLine", "Back line", "Someone standing further back than this is at the cargo and not at the doors. Below 0."),
            ("bootHeight", "Back place up", "Where the bottom of the item goes, just above the boxes. Not used by the golf cart."),
            ("bootFront", "Back place", "Where the item's front edge goes. Below 0. Not used by the golf cart."),
            ("roofHeight", "Roof place up", "Where the bottom of the item goes, just above the boxes."),
            ("roofMiddle", "Roof place", "Where the middle of the item goes."),
            (null, "Only for the player's own car", null),
            ("roofBack", "Back of the roof", "Rows of cargo start here on a long car or a rack."),
            ("cabinEnd", "End of the cabin", "Behind the doors. Another wheelbase mostly changes what is behind this."),
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("model"));
            var shape = serializedObject.FindProperty("shape");
            foreach (var (field, label, tip) in Fields)
            {
                if (field == null) { EditorGUILayout.Space(); EditorGUILayout.LabelField(label, EditorStyles.boldLabel); }
                else EditorGUILayout.PropertyField(shape.FindPropertyRelative(field), new GUIContent(label, tip), true);
            }
            serializedObject.ApplyModifiedProperties();

            var data = (CarBodyData)target;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TowTestSceneBuilder.PrefabPath);
            var body = prefab != null ? prefab.GetComponent<CarBody>() : null;
            var used = body == null ? new List<LoanerBody?>() : CarBodies.All.Where(w => body.DataOf(w) == data).ToList();
            EditorGUILayout.Space();
            if (used.Count == 0) { EditorGUILayout.HelpBox("No body of the JunkCar prefab uses this. Point its CarBody at it.", MessageType.Info); return; }
            var wrong = new List<string>();
            data.Check(BodyShape.Of(used[0]), wrong);
            if (wrong.Count > 0) EditorGUILayout.HelpBox($"{CarBodies.NameOf(used[0])}: {string.Join("; ", wrong)}. The usual number is used for whatever is missing or makes no sense.", MessageType.Warning);
            EditorGUILayout.HelpBox("Cars pick changes up when they are next made, so press Play again. Select a car to see these drawn round it.", MessageType.None);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Put this model on the cars")) CarBodies.Update();
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        static void Draw(CarBody body, GizmoType _)
        {
            var picked = Selection.activeTransform;
            if (picked == null || !picked.IsChildOf(body.transform)) return;
            // The body it has on, or in a prefab whichever one a part is picked of.
            var which = body.Loaner;
            for (int i = 0; i < body.loaners.Length; i++) if (body.loaners[i] != null && picked.IsChildOf(body.loaners[i].transform)) which = (LoanerBody)i;
            var shape = body.ShapeWith(which);
            StretchMap map = which == null && body.TryGetComponent(out CarFitter fitter) ? fitter.Body : default;

            Gizmos.matrix = body.transform.localToWorldMatrix;
            void Label(Vector3 at, string text) => Handles.Label(body.transform.TransformPoint(at), text);
            Gizmos.color = Color.green;
            foreach (var b in shape.boxes)
            {
                float back = map.Map(b.Back), front = map.Map(b.Front);
                Gizmos.DrawWireCube(new Vector3(0f, b.y, (back + front) / 2f), new Vector3(b.width, b.height, front - back));
                Label(new Vector3(b.width / 2f, b.Top, front), b.name);
            }
            Gizmos.color = Color.yellow;
            for (int axle = 0; axle < 4; axle += 2)
            {
                Vector3 left = CarFitter.WheelMount(shape, map, axle), right = CarFitter.WheelMount(shape, map, axle + 1);
                Gizmos.DrawLine(left, right);
                Label(right, axle == 0 ? "front axle" : "rear axle");
            }
            Gizmos.color = Color.cyan;
            foreach (float z in new[] { shape.frontHitch, shape.rearHitch }) Gizmos.DrawWireSphere(new Vector3(0f, shape.hitchHeight, map.Map(z)), 0.08f);
            Gizmos.color = Color.magenta;
            float side = shape.boxes[0].width / 2f + 0.4f;
            Gizmos.DrawLine(new Vector3(-side, 0f, shape.seat), new Vector3(side, 0f, shape.seat));
            Label(new Vector3(side, 0f, shape.seat), "gets out");
            if (Seat(body, which) is Transform seat && seat != null)
            {
                Vector3 hips = body.transform.InverseTransformPoint(seat.position);
                Gizmos.DrawWireSphere(hips, 0.12f);
                if (shape.passengerSeat) Gizmos.DrawWireSphere(new Vector3(-hips.x, hips.y, hips.z), 0.12f);
            }
            Gizmos.color = Color.red;
            float line = map.Map(shape.backLine);
            Gizmos.DrawLine(new Vector3(-side, 0f, line), new Vector3(side, 0f, line));
            Label(new Vector3(side, 0f, line), "back line");
            Gizmos.color = Color.white;
            for (int s = -1; s <= 1; s += 2) Gizmos.DrawWireCube(new Vector3(s * shape.lampX, shape.lampY, map.Map(shape.lampZ)), new Vector3(0.11f, 0.07f, 0.04f));
        }

        // Not through CarParts.Of, which remembers what it finds, and here the prefab is still being edited.
        static Transform Seat(CarBody body, LoanerBody? which)
        {
            if (body.TryGetComponent(out CarParts parts))
            {
                var its = which == null ? parts.own : parts.loaners != null && (int)which < parts.loaners.Length ? parts.loaners[(int)which] : null;
                if (its != null && its.driverSeat != null) return its.driverSeat;
            }
            return CarBody.Parts<Transform>(body, which).LastOrDefault(t => t.name == CarPartNames.DriverSeat);
        }
    }
}
