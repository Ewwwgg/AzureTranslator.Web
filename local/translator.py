"""Loopback-only classroom translator using Argos packages and CTranslate2."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import tempfile
import zipfile
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from urllib.request import Request, urlopen

ROOT = Path(__file__).parent
MODELS = (ROOT / "models.json").resolve()
CACHE = Path(os.environ.get("TRANSLATOR_MODEL_DIR", Path.home() / ".cache" / "AzureTranslator.Web"))
LIMIT = 5000
SUPPORTED = {"en", "uk"}
SENTENCES = re.compile(r"(?:\S.*?)(?:[.!?]+(?=\s|$)|$)")


def parse_args():
    parser = argparse.ArgumentParser(description=__doc__)
    command = parser.add_mutually_exclusive_group(required=True)
    command.add_argument("--setup", action="store_true", help="download and verify models")
    command.add_argument("--serve", action="store_true", help="start local API without network/model downloads")
    parser.add_argument("--port", type=int, default=8766)
    return parser.parse_args()


def manifest():
    return json.loads(MODELS.read_text(encoding="utf-8"))


def sha256(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def get_package(pair, meta):
    CACHE.mkdir(parents=True, exist_ok=True)
    target = CACHE / pair
    if ready(target, meta):
        return
    archive = CACHE / (pair + ".argosmodel")
    if not archive.is_file() or sha256(archive) != meta["sha256"]:
        with tempfile.NamedTemporaryFile(dir=CACHE, delete=False) as out:
            temp = Path(out.name)
        try:
            print(f"Downloading {pair}...", flush=True)
            with urlopen(Request(meta["url"], headers={"User-Agent": "AzureTranslator.Web classroom"}), timeout=120) as response:
                with temp.open("wb") as out:
                    shutil.copyfileobj(response, out, 1024 * 1024)
            if sha256(temp) != meta["sha256"]:
                raise ValueError(f"Checksum mismatch: {pair}")
            temp.replace(archive)
        finally:
            temp.unlink(missing_ok=True)
    target.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive) as zf:
        for filename in meta["files"]:
            src = f'{meta["directory"]}/{filename}'
            dst = target / filename
            dst.parent.mkdir(parents=True, exist_ok=True)
            with zf.open(src) as source, dst.open("wb") as output:
                shutil.copyfileobj(source, output)
    (target / ".ready").write_text(meta["sha256"], encoding="ascii")
    print(f"Ready: {pair}", flush=True)


def ready(target, meta):
    flag = target / ".ready"
    return flag.is_file() and flag.read_text(encoding="ascii") == meta["sha256"] and all(
        (target / f).is_file() for f in meta["files"]
    )


class MosesBpe:
    """Tokenizer expected by the upstream Argos uk → en BPE model."""

    def __init__(self, path, source, target):
        from sacremoses import MosesDetokenizer, MosesPunctNormalizer, MosesTokenizer
        from subword_nmt.apply_bpe import BPE

        self.normalizer = MosesPunctNormalizer(lang=source)
        self.tokenizer = MosesTokenizer(lang=source)
        self.detokenizer = MosesDetokenizer(lang=target)
        with path.open(encoding="utf-8") as file:
            self.bpe = BPE(file)

    def encode(self, value):
        return self.bpe.segment_tokens(self.tokenizer.tokenize(self.normalizer.normalize(value)))

    def decode(self, tokens):
        return self.detokenizer.detokenize(" ".join(tokens).replace("@@ ", "").split())


class Translator:
    def __init__(self):
        import ctranslate2
        from langdetect import DetectorFactory, detect_langs
        from sentencepiece import SentencePieceProcessor

        DetectorFactory.seed = 42
        # Warm the language profiles before accepting connections.
        detect_langs("Hello, this is a sentence in English.")
        self.detect = detect_langs
        self.models = {}
        for pair, meta in manifest().items():
            folder = CACHE / pair
            if not ready(folder, meta):
                raise RuntimeError(f"Missing model {pair}; run --setup")
            path = folder / meta["tokenizer"]
            tokenizer = (MosesBpe(path, *pair.split("-")) if path.name == "bpe.model"
                         else SentencePieceProcessor(model_file=str(path), out_type=str))
            model = ctranslate2.Translator(str(folder / "model"), device="cpu", compute_type="int8", intra_threads=2)
            self.models[pair] = model, tokenizer

    def translate(self, text, source, target):
        from langdetect.lang_detect_exception import LangDetectException

        if not isinstance(text, str) or not text.strip() or len(text) > LIMIT or any(
            0xD800 <= ord(c) <= 0xDFFF for c in text
        ):
            raise ValueError("Text must contain 1 to 5000 characters.")
        if not isinstance(target, str) or target not in SUPPORTED or (
            source is not None and (not isinstance(source, str) or source not in SUPPORTED)
        ):
            raise ValueError("Only English and Ukrainian are available in local mode.")
        detected, score = None, None
        if source is None:
            try:
                prediction = self.detect(text)[0]
            except (LangDetectException, IndexError):
                raise ValueError("Language not recognized; select English or Ukrainian explicitly.") from None
            if prediction.lang not in SUPPORTED:
                # In short phrases the Cyrillic model may predict a neighboring language.
                # An actual Ukrainian-specific character is a useful orthographic cue, not
                # a model confidence.
                if re.search(r"[іїєґ]", text, re.IGNORECASE) and not re.search(r"[ыъэё]", text, re.IGNORECASE):
                    detected = "uk"
                else:
                    raise ValueError("Language not supported or uncertain; select English or Ukrainian explicitly.")
            else:
                detected, score = prediction.lang, float(prediction.prob)
            source = detected
        if source == target:
            return dict(text=text, detectedLanguage=detected, score=score)
        model, tokenizer = self.models[f"{source}-{target}"]
        # Preserve paragraph boundaries; bound work and reject oversized single segments
        # instead of silently letting the model truncate the text.
        result = []
        for line in text.split("\n"):
            segments = [tokenizer.encode(m.group()) for m in SENTENCES.finditer(line.strip())]
            if any(len(segment) > 480 for segment in segments):
                raise ValueError("A sentence is too long for the local model; split it into shorter sentences.")
            if not segments:
                result.append("")
                continue
            rows = model.translate_batch(segments, beam_size=4, max_decoding_length=512)
            result.append(" ".join(tokenizer.decode(r.hypotheses[0]) for r in rows))
        return dict(text="\n".join(result), detectedLanguage=detected, score=score)


class Server(HTTPServer):
    request_queue_size = 8
    allow_reuse_address = True

    def __init__(self, addr, translator):
        super().__init__(addr, Handler)
        self.translator = translator


class Handler(BaseHTTPRequestHandler):
    def setup(self):
        super().setup()
        self.connection.settimeout(10)

    def log_message(self, *_):
        pass  # Do not log user input, query strings or secrets.

    def response(self, status, body):
        message = json.dumps(body, ensure_ascii=False, allow_nan=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(message)))
        self.end_headers()
        self.wfile.write(message)

    def do_GET(self):
        if self.path == "/health":
            self.response(200, {"status": "ok", "provider": "local"})
        else:
            self.response(404, {"error": "Unknown endpoint."})

    def do_POST(self):
        if self.path != "/translate":
            self.response(404, {"error": "Unknown endpoint."})
            return
        if self.headers.get_content_type() != "application/json":
            self.response(415, {"error": "Expected application/json."})
            return
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if not 0 < n <= 32768:
                self.response(413, {"error": "Request too large or empty."})
                return
            body = json.loads(self.rfile.read(n))
            if not isinstance(body, dict):
                raise ValueError("Expected a JSON object.")
            text = self.server.translator.translate(body.get("text"), body.get("source"), body.get("target"))
            self.response(200, text)
        except (json.JSONDecodeError, UnicodeError, RecursionError):
            self.response(400, {"error": "Invalid JSON request."})
        except ValueError as err:
            self.response(400, {"error": str(err)})
        except (OSError, TimeoutError):
            return
        except RuntimeError:
            self.response(503, {"error": "Local model unavailable."})


if __name__ == "__main__":
    args = parse_args()
    if args.setup:
        with ThreadPoolExecutor(max_workers=2) as pool:
            list(pool.map(lambda task: get_package(*task), manifest().items()))
    else:
        with Server(("127.0.0.1", args.port), Translator()) as server:
            print(f"Local model API: http://127.0.0.1:{args.port}", flush=True)
            try:
                server.serve_forever()
            except KeyboardInterrupt:
                pass
