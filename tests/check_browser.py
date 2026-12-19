"""Real browser tests against the locally running MVC and open model."""
import io
import json
import os
import re
import urllib.request
from pathlib import Path

from PIL import Image, ImageChops
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[1]
MVC = os.getenv("MVC_URL", "http://127.0.0.1:5080")
LOCAL = os.getenv("LOCAL_URL", "http://127.0.0.1:8766/translate")
PROFANE = re.compile(r"(?<!\w)(?:fuck(?:ing|ed|er|ers|s)?|shit(?:ty|s)?|damn(?:ed)?|bitch(?:es)?|asshole(?:s)?)(?!\w)", re.I)


def local_request(text, source, target):
    data = json.dumps(dict(text=text, source=source, target=target)).encode()
    req = urllib.request.Request(LOCAL, data, {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60) as response:
        return json.load(response)


def capture(page, filename):
    png = page.screenshot(full_page=True, animations="disabled")
    path = ROOT / "Screenshots" / f"{filename}.webp"
    with Image.open(io.BytesIO(png)) as im:
        original = im.convert("RGB")
        original.save(path, "WEBP", lossless=True, method=6)
        with Image.open(path) as packed:
            assert ImageChops.difference(original, packed.convert("RGB")).getbbox() is None


def main():
    sample = os.getenv("TRANSLATOR_PROFANITY_SAMPLE")
    for candidate in ([sample] if sample else ["Це чортове диво.", "Це лайно.", "Ти сука!", "Якого біса ти тут робиш?", "Чорт забирай!", "Це повне лайно."]):
        p = local_request(candidate, "uk", "en")["text"]
        if PROFANE.search(p):
            sample, unfiltered = candidate, p
            break
    else:
        raise AssertionError("No test input produced a listed English profanity")

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=os.getenv("CHROME_BIN"), args=["--no-sandbox"])
        page = browser.new_page(viewport={"width": 1170, "height": 720})
        page.set_default_timeout(12000)

        def translate(text, source, target, mode="none"):
            assert page.goto(MVC).ok
            page.locator("#Text").fill(text)
            page.locator("#Source").select_option(source)
            page.locator("#Target").select_option(target)
            page.locator(f"#prof-{mode}").check()
            page.get_by_role("button", name="Перекласти").click()
            output = page.locator("#translation-output")
            assert output.count(), page.locator("body").inner_text()
            return output.inner_text()

        result = translate("Ми вивчаємо програмування та створюємо вебзастосунки.", "uk", "en")
        assert re.search(r"programm|coding", result, re.I) and re.search(r"web|app", result, re.I), result
        assert "Локальна" in page.locator("#provider-mode").inner_text()
        assert page.locator("#detected-language").count() == 0
        capture(page, "01-translation")
        print("Manual:", result)

        result = translate("We are learning programming and building web applications.", "", "uk")
        assert re.search(r"програм|коду", result, re.I), result
        assert "Англійська" in page.locator("#detected-language").inner_text()
        capture(page, "02-auto-detect")
        print("Auto:", result)

        assert translate(sample, "uk", "en") == unfiltered
        capture(page, "03-profanity-none")
        masked = translate(sample, "uk", "en", "mask")
        assert "*" in masked and not PROFANE.search(masked), masked
        capture(page, "04-profanity-mask")
        deleted = translate(sample, "uk", "en", "delete")
        assert deleted != unfiltered and not PROFANE.search(deleted) and "*" not in deleted, deleted
        capture(page, "05-profanity-delete")
        print("Profanity:", (unfiltered, masked, deleted))

        page.set_viewport_size({"width": 390, "height": 844})
        assert page.evaluate("document.documentElement.scrollWidth === innerWidth")
        capture(page, "06-mobile")
        page.locator("#Text").fill(" ")
        page.get_by_role("button", name="Перекласти").click()
        assert "Введіть текст" in page.get_by_role("alert").inner_text()
        assert page.request.post(MVC, form={"Text":"bogus", "Target":"en"}).status == 400
        assert page.goto(MVC).ok
        token = page.locator('input[name="__RequestVerificationToken"]').input_value()
        status = lambda **fields: page.request.post(MVC, form={"__RequestVerificationToken":token, **fields}).status
        assert status(Text="a"*501, Target="en") == 400
        assert status(Text="test", Source="en", Target="en") == 400
        assert status(Text="test", Source="xx", Target="en") == 400
        browser.close()

    print("PASS: real local translation both directions, auto detection, three filters, input validation, CSRF, mobile, screenshots.")


if __name__ == "__main__":
    main()
