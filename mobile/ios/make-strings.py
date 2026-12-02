"""Builds mobile/ios/Shared/Localizable.xcstrings and App/InfoPlist.xcstrings from the Android app's strings.xml
(the same keys and translations) plus the iOS-only texts below. Run from the repository root."""
import json
import re
import xml.etree.ElementTree as ET

LANGS = {"en": "values", "zh-Hant": "values-b+zh+Hant", "zh-Hans": "values-b+zh+Hans", "ja": "values-ja", "ko": "values-ko"}
RES = "mobile/android/app/src/main/res/{}/strings.xml"

# Android-only texts the iOS app does not use
SKIP = {"app_name", "add_widget", "scanner_unavailable", "resets_short", "channel_agents", "channel_reminders"}

IOS = {
    "pair_network_note": {
        "en": "iOS asks whether SentriPet may find devices on your local network. Allow it, so the phone can reach the computer.",
        "zh-Hant": "iOS 會詢問是否允許 SentriPet 尋找區域網路上的裝置，請選擇允許，手機才能連到電腦。",
        "zh-Hans": "iOS 会询问是否允许 SentriPet 查找本地网络上的设备，请选择允许，手机才能连到电脑。",
        "ja": "iOS から「ローカルネットワーク上のデバイスの検索」の許可を求められたら、許可してください。スマホがパソコンに接続するために必要です。",
        "ko": "iOS가 로컬 네트워크의 기기를 찾도록 허용할지 물으면 허용을 선택하세요. 휴대폰이 컴퓨터에 연결하려면 필요해요.",
    },
    "scanner_unavailable_ios": {
        "en": "This device cannot scan in the app. Scan the QR code with the Camera app, or paste the link below.",
        "zh-Hant": "這台裝置無法在 App 內掃描。請用「相機」App 掃描 QR code，或在下方貼上連結。",
        "zh-Hans": "这台设备无法在 App 内扫描。请用“相机”App 扫描 QR 码，或在下方粘贴链接。",
        "ja": "この端末ではアプリ内で読み取れません。「カメラ」アプリで QR コードを読み取るか、下にリンクを貼り付けてください。",
        "ko": "이 기기에서는 앱 안에서 스캔할 수 없어요. '카메라' 앱으로 QR 코드를 스캔하거나 아래에 링크를 붙여넣으세요.",
    },
    "pair_save_failed": {
        "en": "The pairing could not be saved on this iPhone. Please try again.",
        "zh-Hant": "無法在這支 iPhone 上儲存配對，請再試一次。",
        "zh-Hans": "无法在这台 iPhone 上保存配对，请再试一次。",
        "ja": "この iPhone にペアリングを保存できませんでした。もう一度お試しください。",
        "ko": "이 iPhone에 페어링을 저장하지 못했어요. 다시 시도해 주세요.",
    },
    # the relay's push carries these keys (aps.alert title-loc-key / loc-key): shown as they are when the notification
    # service extension cannot open the sealed text (the pass ended)
    "push_title": {
        "en": "SentriPet",
        "zh-Hant": "SentriPet",
        "zh-Hans": "SentriPet",
        "ja": "SentriPet",
        "ko": "SentriPet",
    },
    "push_fallback": {
        "en": "An AI on your computer finished or is waiting for you.",
        "zh-Hant": "電腦上的 AI 做完了，或正在等你回應。",
        "zh-Hans": "电脑上的 AI 做完了，或正在等你回应。",
        "ja": "パソコンの AI の作業が終わったか、返事を待っています。",
        "ko": "컴퓨터의 AI가 작업을 마쳤거나 응답을 기다리고 있어요.",
    },
    "add_widget_hint": {
        "en": "To add the widget, touch and hold the Home Screen, tap Edit, then Add Widget, and choose SentriPet.",
        "zh-Hant": "加入小工具：在主畫面長按，點「編輯」再點「加入小工具」，然後選擇 SentriPet。",
        "zh-Hans": "添加小组件：在主屏幕上长按，轻点“编辑”再轻点“添加小组件”，然后选择 SentriPet。",
        "ja": "ウィジェットを追加するには、ホーム画面を長押しして「編集」、「ウィジェットを追加」の順にタップし、SentriPet を選びます。",
        "ko": "위젯을 추가하려면 홈 화면을 길게 누르고 '편집', '위젯 추가'를 차례로 누른 뒤 SentriPet을 고르세요.",
    },
}

INFO = {
    "NSCameraUsageDescription": {
        "en": "SentriPet uses the camera only to scan the pairing QR code shown by the desktop app.",
        "zh-Hant": "SentriPet 只用相機掃描電腦上顯示的配對 QR code。",
        "zh-Hans": "SentriPet 只用相机扫描电脑上显示的配对 QR 码。",
        "ja": "SentriPet はパソコンに表示されるペアリング用 QR コードの読み取りにのみカメラを使います。",
        "ko": "SentriPet은 컴퓨터에 표시된 페어링 QR 코드를 스캔할 때만 카메라를 사용해요.",
    },
    "NSLocalNetworkUsageDescription": {
        "en": "SentriPet fetches your AI usage from the SentriPet app on your computer over your Wi-Fi.",
        "zh-Hant": "SentriPet 透過 Wi-Fi 向你電腦上的 SentriPet 取得 AI 用量。",
        "zh-Hans": "SentriPet 通过 Wi-Fi 从你电脑上的 SentriPet 获取 AI 用量。",
        "ja": "SentriPet は Wi-Fi 経由でパソコンの SentriPet から AI の使用量を取得します。",
        "ko": "SentriPet은 Wi-Fi를 통해 컴퓨터의 SentriPet에서 AI 사용량을 가져와요.",
    },
}


def android_text(s):
    # Android escapes and placeholders: \' \" and %1$s / %1$d (all values are passed as strings on iOS)
    s = s.replace("\\'", "'").replace('\\"', '"').replace("\\n", "\n")
    return re.sub(r"%(\d+)\$[sd]", r"%\1$@", s)


def catalog(table):
    strings = {}
    for key in sorted(table):
        strings[key] = {
            "extractionState": "manual",
            "localizations": {
                lang: {"stringUnit": {"state": "translated", "value": table[key][lang]}} for lang in LANGS if lang in table[key]
            },
        }
    return {"sourceLanguage": "en", "strings": strings, "version": "1.0"}


table = {}
for lang, folder in LANGS.items():
    root = ET.parse(RES.format(folder)).getroot()
    for e in root.findall("string"):
        key = e.get("name")
        if key in SKIP or e.get("translatable") == "false":
            continue
        table.setdefault(key, {})[lang] = android_text("".join(e.itertext()))
for key, values in IOS.items():
    table[key] = values

missing = [(k, l) for k in table for l in LANGS if l not in table[k]]
assert not missing, missing

for path, data in [("mobile/ios/Shared/Localizable.xcstrings", catalog(table)), ("mobile/ios/App/InfoPlist.xcstrings", catalog(INFO))]:
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2, sort_keys=True)
        f.write("\n")
    print(path, len(data["strings"]), "keys")
