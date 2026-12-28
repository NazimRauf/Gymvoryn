# Animation guidelines

Use animation to indicate a change of state. Keep focus and keyboard controls available throughout transitions.

- Motion handles form and page entry, menus, validation feedback, dialog transitions and toasts. MotionConfig follows the system reduced-motion setting. The dashboard workspace loads after authenticated identity resolution.
- GSAP is imported separately for the ambient photograph drift. A 22-second forward pass scales the background from 1 to 1.05, then reverses. Cleanup reverts the tween on unmount. Reduced-motion users skip the import and effect.
- CSS handles the sidebar width and drawer translation, buttons, surfaces, progress spinner and loading skeleton. Most transitions use the shared 220ms token. The reduced-motion media query removes CSS animation and transitions. Motion can still use simple opacity feedback.
- Avoid autoplay video, continuous chart animations and remote animation dependencies. Operational charts should render only when an authorized source supplies actual values. Load expensive visualization libraries only on views that need them.

Chrome checks run with reduced motion and assert the media query and zero CSS transition duration. Frame timing, full-motion performance on low-end reception PCs and assistive-device usability require separate manual evaluation.
