// The learner side of the sample. It runs in a frame without an origin, beside no other code, and receives
// only the fields that the manifest declares. What it saves stays within the declared state size.
"use strict";

enlightComponent(({ root, data, state, complete, save }) => {
  // Positions of ticked items. Only as many as the declared 200 characters hold are kept.
  const ticked = new Set(Array.isArray(state?.ticked) ? state.ticked : []);
  const list = document.createElement("ul");
  const status = document.createElement("p");
  status.setAttribute("role", "status");

  const report = () => {
    const done = data.items.every((_, at) => ticked.has(at));
    status.textContent = done ? "Every item is ticked." : `${ticked.size} of ${data.items.length} ticked.`;
    if (done) complete();
  };

  data.items.forEach((item, at) => {
    const box = document.createElement("input");
    box.type = "checkbox";
    box.checked = ticked.has(at);
    box.addEventListener("change", () => {
      if (box.checked) ticked.add(at); else ticked.delete(at);
      save({ ticked: [...ticked] });
      report();
    });
    const label = document.createElement("label");
    label.dir = "auto";
    label.append(box, ` ${item}`);
    const row = document.createElement("li");
    row.append(label);
    list.append(row);
  });

  root.append(list, status);
  report();
});
