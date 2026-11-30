/*
    THE DESCRIPTION EDITOR'S FIELD. Blazor neither binds this textarea's value nor handles its input: re-rendering the
    whole text on every keystroke is what made typing slow, and an async round trip let a keystroke land between a change
    to the replica and the field showing it.

    The browser paints the keystroke on its own; the component records it after that frame, comparing the field with the
    text it last wrote there. Every read and write the component makes is synchronous (it imports this module in-process),
    so a remote change is recorded, applied and written back with no input event in between.
*/

const recorders = new WeakMap();

/**
 * Starts the editor on a textarea: writes its text, records what is typed after the frame that paints it, and hands an
 * Esc to the component before anything else that listens for it.
 */
export function attach(field, editor, value) {
    if (!(field instanceof HTMLTextAreaElement)) {
        return;
    }

    detach(field);

    const controller = new AbortController();
    const state = { editor, controller, scheduled: false };

    recorders.set(field, state);
    field.value = value;

    field.addEventListener('input', () => {
        if (state.scheduled) {
            return;
        }

        state.scheduled = true;

        const record = () => {
            if (!state.scheduled) {
                return;
            }

            state.scheduled = false;

            if (recorders.get(field) === state) {
                editor.invokeMethod('Absorb');
            }
        };

        // After the frame that paints the keystroke: the person sees the character before the merge does its work. A page
        // the browser is not painting runs no animation frame, so a timer records it regardless.
        requestAnimationFrame(() => setTimeout(record, 0));
        setTimeout(record, 100);
    }, { signal: controller.signal });

    // On the field itself, so it runs before the panel's own Esc handler, which must see that this Esc was taken.
    field.addEventListener('keydown', event => {
        if (event.key === 'Escape') {
            editor.invokeMethod('Escape');
        }
    }, { signal: controller.signal });
}

/**
 * Stops recording a textarea.
 */
export function detach(field) {
    recorders.get(field)?.controller.abort();
    recorders.delete(field);
}

/**
 * The textarea's value, or null when it holds an unpaired surrogate: crossing into .NET would turn that into a
 * replacement character the person never typed, so it is never handed over.
 */
export function valueOf(field) {
    if (!(field instanceof HTMLTextAreaElement)) {
        return '';
    }

    return field.value.isWellFormed() ? field.value : null;
}

/**
 * The selection of a textarea as [start, end], in UTF-16 code units.
 */
export function selectionOf(field) {
    return field instanceof HTMLTextAreaElement ? [field.selectionStart, field.selectionEnd] : [0, 0];
}

/**
 * Writes a textarea's value and, if it still has focus, its selection; a caret is never placed in a field the person has
 * left.
 */
export function write(field, value, start, end) {
    if (!(field instanceof HTMLTextAreaElement)) {
        return;
    }

    if (field.value !== value) {
        field.value = value;
    }

    if (document.activeElement === field) {
        field.setSelectionRange(start, end);
    }
}
