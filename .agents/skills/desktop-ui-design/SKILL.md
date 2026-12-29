---
name: desktop-ui-design
description: Design or refine calm, information-dense desktop interfaces in an OpenAI ChatGPT/Codex-like visual language. Use for application UI work, not for marketing pages or brand-led visual redesigns.
---

# Desktop UI Design

Create desktop product interfaces that feel quiet, clear, and dependable: a restrained white-and-gray foundation, readable structure, and interaction patterns that remain stable as data and state change. Apply this as a visual and UX direction, not as a replacement for the project's established technology, components, accessibility requirements, or product conventions.

## Start from the existing product

- Inspect the current component system, layout patterns, routes, data model, and project-specific requirements before proposing or changing UI.
- Extend established primitives and tokens when they fit. Do not introduce a new framework, icon set, or visual system solely to follow this skill.
- Preserve the task's information hierarchy and workflow. Simplify presentation without hiding needed operational context.

## Visual language

- Use white and neutral gray as the main surfaces. Reserve color for meaning, priority, or a small number of primary actions; do not use decorative gradients or patterned backgrounds.
- Prefer thin, low-contrast separators over heavy containers. Use modest corner radii and limited elevation.
- Use monochrome outline icons with clear labels or accessible names when their meaning is not unmistakable. Keep icon size, stroke, and alignment consistent.
- Favor a small type scale, system or project-provided fonts, calm spacing, and a strong alignment grid. Maintain sufficient contrast and visible keyboard focus.
- Remove explanatory filler, ornamental artwork, redundant badges, and card nesting. Introduce a card only when it creates a real grouping, boundary, or interaction surface.

## Dense, stable workspaces

- For operational UI, keep useful information dense and scannable. Use tables, rows, toolbars, side panels, and compact summaries where they serve the workflow; do not turn each record into a large card.
- Keep primary controls in consistent locations across comparable views. Avoid controls that jump when content loads, filters change, or selection changes.
- Give important table columns deliberate widths; preserve a stable reading order, sensible truncation, and responsive behavior. Let low-value content yield space first.
- Make row selection and its available actions explicit. For bulk actions, show the selection count and keep the action area predictable without obscuring the data.

## Interaction and state coverage

Design and inspect the UI beyond its populated happy path:

- Loading/searching: retain page structure and show progress near the affected content without layout shifts.
- Empty/zero results: distinguish “no data yet” from “no matches,” and offer a relevant next step only when one exists.
- Error: state what failed in plain language, preserve recoverable context, and offer retry or correction when appropriate.
- Selection, hover, focus, disabled, and success states: make them perceivable without relying on color alone.

Before handoff, check the implemented view at realistic narrow and wide desktop widths, with long labels and representative data. Confirm that keyboard navigation, text resizing, and assistive labels still work.

## Using alongside other skills

When `make-interfaces-feel-better` is available or requested, use it alongside this skill: let it improve usability and polish while this skill keeps the visual direction restrained, information-dense, and stable. Reconcile conflicts in favor of the user's request and existing project requirements.

## References

Use these as directional references when current OpenAI-native patterns are relevant; they are not a mandate to copy components or override the host product.

- [OpenAI Apps SDK UI](https://openai.github.io/apps-sdk-ui/)
- [OpenAI plugin UI guidelines](https://developers.openai.com/plugins/concepts/ui-guidelines)
