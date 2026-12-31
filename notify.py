"""Optional local count watcher. Preview by default. Never opens audit data."""
import argparse
import http.client
import json
import os
from pathlib import Path
import re
import smtplib
import ssl
import time
from email.message import EmailMessage
from urllib.parse import urlencode


def read_counts(path):
    with path.open('rb') as stream:
        raw = stream.read(129)
    if len(raw) > 128:
        raise ValueError()
    data = json.loads(raw)
    if not isinstance(data, dict) or set(data) != {'high', 'critical'}:
        raise ValueError()
    result = data['high'], data['critical']
    if any(type(n) is not int or not 0 <= n <= 35000 for n in result) or sum(result) > 35000:
        raise ValueError()
    return result


def message(pair):
    high, critical = pair
    return f'BLINDSPOT | Critical {critical} | High {high} | Review the local console.'


def deliver(channel, pair):
    text = message(pair)
    if channel == 'preview':
        print(text, flush=True)
        return
    context = ssl.create_default_context()
    if channel == 'telegram':
        token, chat = os.environ['BLINDSPOT_BOT_TOKEN'], os.environ['BLINDSPOT_CHAT_ID']
        if not re.fullmatch(r'[0-9]+:[A-Za-z0-9_-]+', token) or not re.fullmatch(r'-?[0-9]+', chat):
            raise ValueError()
        conn = http.client.HTTPSConnection('api.telegram.org', timeout=12, context=context)
        try:
            conn.request('POST', '/bot' + token + '/sendMessage',
                         urlencode({'chat_id': chat, 'text': text}),
                         {'Content-Type': 'application/x-www-form-urlencoded'})
            reply = conn.getresponse()
            if reply.status != 200 or json.loads(reply.read(65536)).get('ok') is not True:
                raise RuntimeError()
        finally:
            conn.close()
    elif channel == 'email':
        mail = EmailMessage()
        mail['Subject'] = 'BLINDSPOT | Review needed'
        mail['To'] = os.environ['BLINDSPOT_TO']
        mail['From'] = os.environ['BLINDSPOT_FROM']
        mail.set_content(text)
        with smtplib.SMTP_SSL(os.environ['BLINDSPOT_SMTP'], 465, timeout=12, context=context) as server:
            server.login(os.environ['BLINDSPOT_USER'], os.environ['BLINDSPOT_PASSWORD'])
            if server.send_message(mail):
                raise RuntimeError()
    else:
        raise ValueError()


def increased(old, current):
    return any(a > b for a, b in zip(current, old))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--send', choices=['email', 'telegram'], default='preview')
    args = parser.parse_args()
    path = Path(os.environ['LOCALAPPDATA']) / 'OlympusBlindSpot' / 'Private' / 'review-counts.json'
    previous = read_counts(path)
    print('Watching for increases. Ctrl+C stops the watcher.', flush=True)
    if args.send == 'preview':
        deliver('preview', previous)
    due = 0
    while True:
        time.sleep(10)
        current = read_counts(path)
        if not increased(previous, current):
            previous = current
            continue
        if time.monotonic() >= due:
            deliver(args.send, current)
            previous = current
            due = time.monotonic() + 300


if __name__ == '__main__':
    try:
        main()
    except KeyboardInterrupt:
        pass
    except FileNotFoundError:
        raise SystemExit('No count file. Turn on Write counts in Agents.')
    except Exception:
        # Provider exceptions can contain credentials, chat IDs or email addresses.
        raise SystemExit('Stopped. Check local configuration and delivery settings.') from None
