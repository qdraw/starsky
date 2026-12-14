import { createEvent, fireEvent, waitFor } from "@testing-library/dom";
import { render } from "@testing-library/react";
import { act } from "react";
import FormControl from "./form-control";

describe("FormControl", () => {
  it("renders", () => {
    const item = render(
      <FormControl contentEditable={true} onBlur={() => {}} name="test">
        &nbsp;
      </FormControl>
    );
    expect(item).toBeTruthy();
  });

  describe("with events", () => {
    beforeAll(() => {
      (window as { getSelection: () => void }).getSelection = () => {
        return {
          removeAllRanges: () => {}
        };
      };
    });

    it("limitLengthKey - null/nothing", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          test
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];

      const keyDownEvent = createEvent.keyDown(formControl, {
        key: "x",
        code: "x"
      });

      act(() => {
        fireEvent(formControl, keyDownEvent);
      });

      await waitFor(() => expect(keyDownEvent.defaultPrevented).toBeFalsy());

      component.unmount();
    });

    it("limitLengthKey - keydown max limit/preventDefault", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          123456789
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];

      expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy();

      formControl.innerHTML += 1;

      const keyDownEvent = createEvent.keyDown(formControl, {
        key: "x",
        code: "x"
      });

      act(() => {
        fireEvent(formControl, keyDownEvent);
      });

      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeTruthy()
      );

      await waitFor(() => expect(keyDownEvent.defaultPrevented).toBeTruthy());

      component.unmount();
    });

    it("limitLengthKey - keydown max limit but allow control/command a", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          123456789
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      const keyDownEvent = createEvent.keyDown(formControl, {
        key: "a",
        code: "a",
        metaKey: true
      });

      act(() => {
        fireEvent(formControl, keyDownEvent);
      });

      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      await waitFor(() => expect(keyDownEvent.defaultPrevented).toBeFalsy());

      component.unmount();
    });

    it("limitLengthKey - keydown max limit but allow control/command e", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          123456789
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      const keyDownEvent = createEvent.keyDown(formControl, {
        key: "e",
        code: "e",
        ctrlKey: true
      });

      fireEvent(formControl, keyDownEvent);

      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      await waitFor(() => expect(keyDownEvent.defaultPrevented).toBeFalsy());

      component.unmount();
    });

    it("limitLengthKey - keydown ok", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          123456
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      const keyDownEvent = createEvent.keyDown(formControl, {
        key: "x"
      });

      act(() => {
        fireEvent(formControl, keyDownEvent);
      });

      await waitFor(() =>
        expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy()
      );

      await waitFor(() => expect(keyDownEvent.defaultPrevented).toBeFalsy());

      component.unmount();
    });

    it("limitLengthPaste - copy -> paste limit/preventDefault", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          987654321
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];

      const pasteEvent = createEvent.paste(formControl, {
        clipboardData: {
          getData: () => "10"
        }
      });

      act(() => {
        fireEvent(formControl, pasteEvent);
      });

      // limit!
      await waitFor(() => expect(pasteEvent.defaultPrevented).toBeTruthy());

      component.unmount();
    });

    it("limitLengthPaste - copy -> paste ok (plain text, default prevented)", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          987654321
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];

      const pasteEvent = createEvent.paste(formControl, {
        clipboardData: {
          getData: () => "1"
        }
      });

      act(() => {
        fireEvent(formControl, pasteEvent);
      });

      // always plain text insert, never the rich html (inline styles break the CSP)
      await waitFor(() => expect(pasteEvent.defaultPrevented).toBeTruthy());

      component.unmount();
    });

    it("limitLengthPaste - fires an input event so parents see the pasted text", () => {
      const onInput = jest.fn();
      const component = render(
        <FormControl contentEditable={true} maxlength={100} onInput={onInput} name="test">
          a
        </FormControl>
      );
      const formControl = component.container.getElementsByClassName("form-control")[0];
      const range = document.createRange();
      range.selectNodeContents(formControl);
      range.collapse(false);
      const spy = jest.spyOn(globalThis, "getSelection").mockReturnValue({
        rangeCount: 1,
        getRangeAt: () => range,
        removeAllRanges: jest.fn(),
        addRange: jest.fn()
      } as unknown as Selection);

      act(() => {
        fireEvent(
          formControl,
          createEvent.paste(formControl, { clipboardData: { getData: () => "b" } })
        );
      });
      spy.mockRestore();

      expect(formControl.textContent).toBe("ab");
      expect(onInput).toHaveBeenCalledTimes(1);
      component.unmount();
    });

    describe("paste as plain text", () => {
      const renderAndPaste = (text: string) => {
        const component = render(
          <FormControl contentEditable={true} maxlength={100} onBlur={() => {}} name="test">
            a
          </FormControl>
        );
        const formControl = component.container.getElementsByClassName("form-control")[0];
        const pasteEvent = createEvent.paste(formControl, {
          clipboardData: { getData: () => text }
        });
        act(() => {
          fireEvent(formControl, pasteEvent);
        });
        return { component, formControl };
      };

      afterEach(() => {
        jest.restoreAllMocks();
      });

      it("inserts a text node at the selection", () => {
        const component = render(
          <FormControl contentEditable={true} maxlength={100} onBlur={() => {}} name="test">
            a
          </FormControl>
        );
        const formControl = component.container.getElementsByClassName("form-control")[0];
        const range = document.createRange();
        range.selectNodeContents(formControl);
        range.collapse(false);
        const selection = {
          rangeCount: 1,
          getRangeAt: () => range,
          removeAllRanges: jest.fn(),
          addRange: jest.fn()
        };
        jest.spyOn(globalThis, "getSelection").mockReturnValue(selection as unknown as Selection);

        const pasteEvent = createEvent.paste(formControl, {
          clipboardData: { getData: () => "plain" }
        });
        act(() => {
          fireEvent(formControl, pasteEvent);
        });

        expect(formControl.textContent).toBe("aplain");
        expect(selection.addRange).toHaveBeenCalled();
        component.unmount();
      });

      it("does nothing when there is no selection", () => {
        jest.spyOn(globalThis, "getSelection").mockReturnValue(null);

        const { component, formControl } = renderAndPaste("plain");

        expect(formControl.textContent).toBe("a");
        component.unmount();
      });
    });

    it("limitLengthBlur - null/nothing", async () => {
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={() => {}} name="test">
          &nbsp;
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      const blurEvent = createEvent.blur(formControl);

      act(() => {
        formControl.innerHTML = "";
        fireEvent(formControl, blurEvent);
      });

      await waitFor(() => expect(blurEvent.defaultPrevented).toBeFalsy());

      component.unmount();
    });

    it("limitLengthBlur - onBlur pushed/ok", async () => {
      const onBlurSpy = jest.fn();

      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={onBlurSpy} name="test">
          test
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      const blurEvent = createEvent.blur(formControl);

      act(() => {
        formControl.innerHTML += "1";
        fireEvent(formControl, blurEvent);
      });

      expect(component.container.getElementsByClassName("warning-box").length).toBeFalsy();

      onBlurSpy.mockReset();
      component.unmount();
    });

    it("limitLengthBlur - onBlur limit/preventDefault", () => {
      const onBlurSpy = jest.fn();
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={onBlurSpy} name="test123">
          012345678919000000
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      const blurEvent = createEvent.blur(formControl);

      // need to dispatch on child element
      act(() => {
        formControl.innerHTML += "1";
        fireEvent(formControl, blurEvent);
      });

      expect(component.container.getElementsByClassName("warning-box").length).toBeTruthy();

      component.unmount();
    });

    it("limitLengthBlur - onBlur limit", () => {
      const onBlurSpy = jest.fn();
      const component = render(
        <FormControl contentEditable={true} maxlength={10} onBlur={onBlurSpy} name="test">
          1234567890123
        </FormControl>
      );

      const formControl = component.container.getElementsByClassName("form-control")[0];
      const blurEvent = createEvent.blur(formControl);

      // need to dispatch on child element
      act(() => {
        formControl.innerHTML += "1";
        fireEvent(formControl, blurEvent);
      });

      expect(component.container.getElementsByClassName("warning-box").length).toBeTruthy();

      component.unmount();
    });
  });

  it("calls onKeyDown prop when key is pressed", () => {
    const onKeyDown = jest.fn();
    const { getByTestId } = render(
      <FormControl
        contentEditable={true}
        name="test"
        onKeyDown={onKeyDown}
        data-test="form-control-test"
      >
        Test content
      </FormControl>
    );
    const div = getByTestId("form-control-test");
    fireEvent.keyDown(div, { key: "A", code: "KeyA" });
    expect(onKeyDown).toHaveBeenCalled();
  });

  it("does not throw if onKeyDown is not provided", () => {
    const { getByTestId } = render(
      <FormControl contentEditable={true} name="test" data-test="form-control-test">
        Test content
      </FormControl>
    );
    const div = getByTestId("form-control-test");
    expect(() => {
      fireEvent.keyDown(div, { key: "A", code: "KeyA" });
    }).not.toThrow();
  });

  it("sets a placeholder attribute when provided", () => {
    const { getByTestId } = render(
      <FormControl
        contentEditable={true}
        name="test"
        placeholder="Type a title"
        data-test="form-control-test"
      />
    );

    const div = getByTestId("form-control-test");
    expect(div.getAttribute("data-placeholder")).toBe("Type a title");
  });

  it("does not set placeholder attribute when omitted", () => {
    const { getByTestId } = render(
      <FormControl contentEditable={true} name="test" data-test="form-control-test" />
    );

    const div = getByTestId("form-control-test");
    expect(div.getAttribute("data-placeholder")).toBeNull();
  });
});
