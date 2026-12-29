// The editor side of the sample. It runs in the sandboxed worker and reaches nothing but `enlight`.
"use strict";

const itemsOf = (payload) => {
  try {
    const items = JSON.parse(payload).items;
    return Array.isArray(items) ? items.map((item) => String(item).trim()) : [];
  } catch {
    return [];
  }
};

const finding = (severity, code, message, repair, nodeId) => ({ severity, code, message, repair, nodeId });

// Called for each activity of this type before publishing.
enlight.activity("dev.enlight.sample.checklist", (activity) => {
  const items = itemsOf(activity.payload);
  return items.length === 0 || items.some((item) => item === "")
    ? [finding("Error", "empty-item", "A checklist needs items with text.", "Write every item or remove it.")]
    : [];
});

// Sees the activities of this module only; this one compares them with each other.
enlight.validator("dev.enlight.sample.checklist.items", ({ activities }) =>
  activities
    .filter((activity) => new Set(itemsOf(activity.payload)).size < itemsOf(activity.payload).length)
    .map((activity) =>
      finding("Warning", "repeated-item", "An item is listed twice.", "Remove one of them.", activity.nodeId)));

enlight.command("dev.enlight.sample.checklist.count", () => {
  const components = enlight.course.outline().filter((node) => node.kind === "Component");
  enlight.ui.notify(`The course has ${components.length} components.`);
});
