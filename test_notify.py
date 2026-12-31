import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
import notify


class NotificationTests(unittest.TestCase):
    def test_counts_only(self):
        with tempfile.TemporaryDirectory() as folder:
            f = Path(folder) / 'counts'
            f.write_text('{"high":1,"critical":2}')
            self.assertEqual(notify.read_counts(f), (1, 2))
            for invalid in [True, -1, 35000, 'private', 0.3, None]:
                f.write_text(json.dumps(dict(high=invalid, critical=1)))
                with self.assertRaises(ValueError):
                    notify.read_counts(f)
            f.write_text('{"high":1,"critical":2,"host":"secret"}')
            with self.assertRaises(ValueError):
                notify.read_counts(f)
        self.assertFalse(notify.increased((3, 1), (3, 1)))
        self.assertTrue(notify.increased((3, 1), (2, 2)))

    @patch.dict('os.environ', BLINDSPOT_CHAT_ID='-123', BLINDSPOT_BOT_TOKEN='123:example')
    @patch('notify.http.client.HTTPSConnection')
    def test_fake_bot(self, client):
        response = client.return_value.getresponse.return_value
        response.status = 200
        response.read.return_value = b'{"ok":true}'
        notify.deliver('telegram', (2, 1))
        self.assertEqual(client.call_args.args[0], 'api.telegram.org')
        self.assertIn('Critical+1', client.return_value.request.call_args.args[2])
        response.status = 403
        with self.assertRaises(RuntimeError):
            notify.deliver('telegram', (1, 1))

    @patch.dict('os.environ', BLINDSPOT_TO='test@example.org', BLINDSPOT_FROM='local@example.org',
                BLINDSPOT_USER='user', BLINDSPOT_PASSWORD='unused', BLINDSPOT_SMTP='smtp.example.org')
    @patch('notify.smtplib.SMTP_SSL')
    def test_fake_mail(self, client):
        server = client.return_value.__enter__.return_value
        server.send_message.return_value = {}
        notify.deliver('email', (3, 0))
        self.assertEqual(server.send_message.call_args.args[0].get_content().strip(), notify.message((3, 0)))
