# Ivy Say motion

Ivy Say is a native WPF application, not a React or web app. Its motion is implemented in WPF without shipping a browser, copying a paid component, or requiring a new runtime. The interaction patterns were informed by the publicly described component categories in [Skiper UI](https://skiper-ui.com/docs/quick-start), [affectUI](https://github.com/flohoeller/affectui-components), [HorizonX](https://horizonx.so/explore/ui-motion-kit), and [Transitions.dev](https://github.com/Jakubantalik/transitions.dev): directional page changes, origin-aware menu entrances, state changes, tactile controls, and switch transitions. These are original implementations, not copied library source. Some of those collections have paid or custom-licensed components; no premium code is included.

- **Navigation and tabs:** the selected page changes immediately; a short directional settle communicates where it came from, while the leaf-coloured sidebar marker follows the active destination. Repeated navigation replaces the prior animation.
- **Buttons and switches:** the button's visual surface responds to mouse and keyboard without shrinking its hit target. Switches settle to the correct position both on and off.
- **Dialogs, menus, and inline panels:** quiet, short entrances; focus and commands are available immediately. No close is delayed by animation.
- **Dictation:** the Bud and status remain the source of truth. State transitions are animated only when the actual state changes, never on every streaming text update.
- **Garden:** its existing word milestones and gentle independent motion remain intact.

`MotionSpec` defines durations and distances by purpose. `Lively`, `MotionButton`, and `MotionSwitch` provide the reusable native behaviors. Windows' animation setting and high-contrast mode disable decorative movement; looping visuals unsubscribe while hidden or unloaded. Controls retain their keyboard behavior and visible labels when motion is disabled.
