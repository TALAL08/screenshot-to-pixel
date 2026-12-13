"""Run against an isolated migrated/bootstrap PostgreSQL API, never a live business.
LEDGERLY_API_URL, LEDGERLY_TEST_EMAIL, LEDGERLY_TEST_PASSWORD are required.
"""
import json, os, uuid, urllib.request, urllib.error
from datetime import date
base = os.environ.get('LEDGERLY_API_URL', 'http://localhost:5000/api').rstrip('/')
token = None
checks = 0

def request(method, path, body=None, status=200, authenticated=True):
    global checks
    headers = {'Content-Type': 'application/json', 'Origin': 'http://localhost:8080'}
    if authenticated and token:
        headers['Authorization'] = 'Bearer ' + token
    req = urllib.request.Request(base + path, data=json.dumps(body).encode() if body is not None else None, headers=headers, method=method)
    try:
        response = urllib.request.urlopen(req)
    except urllib.error.HTTPError as e:
        response = e
    raw = response.read()
    assert response.code == status, (method, path, response.code, raw.decode())
    assert response.headers.get('Access-Control-Allow-Origin') == 'http://localhost:8080', (method, path, 'Missing CORS header')
    checks += 1
    return json.loads(raw) if raw else None

suffix = uuid.uuid4().hex[:10]
today = date.today().isoformat()
for path in ['/customers', '/vendors', '/products', '/sales', '/purchases', '/payments', '/dashboard/summary', '/settings', '/users/me', '/audit-logs', '/reports/sales']:
    request('GET', path, status=401, authenticated=False)
request('POST', '/auth/login', {'email': os.environ['LEDGERLY_TEST_EMAIL'], 'password': 'not-the-password'}, status=401, authenticated=False)
auth = request('POST', '/auth/login', {'email': os.environ['LEDGERLY_TEST_EMAIL'], 'password': os.environ['LEDGERLY_TEST_PASSWORD']}, authenticated=False)
token = auth['accessToken']
profile = request('GET', '/users/me')
updated_profile = request('PUT', '/users/me', {'displayName': 'Test owner', 'email': profile['email']})
assert updated_profile['displayName'] == 'Test owner'
request('GET', '/customers?pageSize=101', status=400)
party = {'name': 'Test ' + suffix, 'company': 'Test company', 'email': 'qa@example.test', 'phone': '+920000000', 'status': 'Active', 'balanceDue': 0, 'lastOrderAt': today, 'lastPurchaseAt': today}
c = request('POST', '/customers', party, 201)
v = request('POST', '/vendors', party, 201)
payload = {'name': 'Test item', 'sku': 'TEST-' + suffix, 'category': 'Tests', 'stockQuantity': 5, 'reorderLevel': 2, 'unitPrice': 100}
p = request('POST', '/products', payload, 201)
request('POST', '/products', payload, 409)
request('POST', '/products', {**payload, 'sku': 'negative-' + suffix, 'stockQuantity': -1}, 400)
sale = {'customerId': c['id'], 'issueDate': today, 'dueDate': today, 'items': [{'productId': p['id'], 'quantity': 2, 'unitPrice': 100}]}
s = request('POST', '/sales', sale, 201)
assert s['total'] == 200 and s['status'] == 'Pending'
assert request('GET', '/products/' + p['id'])['stockQuantity'] == 3
assert request('GET', '/customers/' + c['id'])['balanceDue'] == 200
request('POST', '/sales', {**sale, 'items': [{'productId': p['id'], 'quantity': 4, 'unitPrice': 100}]}, 422)
request('POST', '/sales', {**sale, 'items': []}, 400)
request('POST', '/sales', {**sale, 'items': sale['items'] * 2}, 422)
request('POST', '/sales', {**sale, 'items': [{'productId': p['id'], 'quantity': 1, 'unitPrice': 1.001}]}, 422)
assert request('GET', '/products/' + p['id'])['stockQuantity'] == 3
payment = {'partyId': c['id'], 'partyType': 'Customer', 'paymentDate': today, 'method': 'Cash', 'amount': 201}
request('POST', '/payments', payment, 422)
request('POST', '/payments', {**payment, 'amount': 200}, 201)
assert request('GET', '/customers/' + c['id'])['balanceDue'] == 0
assert request('GET', '/sales/' + s['id'])['status'] == 'Paid'
paid = request('GET', '/sales?status=Paid')
assert any(x['id'] == s['id'] for x in paid['items'])
ledger = request('GET', '/customers/' + c['id'] + '/ledger')
assert ledger['total'] == 3 and ledger['items'][-1]['balance'] == 0
last = request('GET', '/customers/' + c['id'] + '/ledger?page=3&pageSize=1')
assert last['items'][0]['balance'] == 0
purchase = {'vendorId': v['id'], 'orderDate': today, 'expectedAt': today, 'items': [{'productId': p['id'], 'quantity': 4, 'unitCost': 50}]}
po = request('POST', '/purchases', purchase, 201)
assert po['status'] == 'Ordered' and po['total'] == 200
assert request('GET', '/products/' + p['id'])['stockQuantity'] == 3
assert request('POST', '/purchases/' + po['id'] + '/receive', {})['status'] == 'Received'
request('POST', '/purchases/' + po['id'] + '/receive', {}, 409)
assert request('GET', '/products/' + p['id'])['stockQuantity'] == 7
request('POST', '/payments', {**payment, 'partyId': v['id'], 'partyType': 'Vendor', 'amount': 200}, 201)
assert request('GET', '/vendors/' + v['id'])['balanceDue'] == 0
assert request('GET', '/vendors/' + v['id'] + '/ledger')['items'][-1]['balance'] == 0
request('PUT', '/customers/' + c['id'], {**party, 'name': 'Updated ' + suffix})
request('PUT', '/customers/' + c['id'], {**party, 'balanceDue': 100}, 422)
request('PUT', '/products/' + p['id'], {**payload, 'stockQuantity': 7})
assert request('GET', '/products?search=TEST-' + suffix)['total'] == 1
unused = request('POST', '/customers', {**party, 'name': 'Unused ' + suffix}, 201)
request('DELETE', '/customers/' + unused['id'], status=204)
request('GET', '/customers/' + unused['id'], status=404)
request('DELETE', '/products/' + p['id'], status=409)
request('DELETE', '/customers/' + c['id'], status=409)
request('GET', '/dashboard/summary')
for path in ['/reports/sales', '/reports/purchases', '/reports/outstanding', '/audit-logs', '/payments', '/settings']:
    request('GET', path)
settings = request('PUT', '/settings', {'businessName': 'Ledgerly QA', 'currency': 'PKR', 'timezone': 'Asia/Karachi'})
assert settings['currency'] == 'PKR'
request('PUT', '/settings', {'businessName': 'Ledgerly QA', 'currency': 'USD', 'timezone': 'Asia/Karachi'}, 400)
rotated = request('POST', '/auth/refresh-token', {'refreshToken': auth['refreshToken']}, authenticated=False)
request('POST', '/auth/refresh-token', {'refreshToken': auth['refreshToken']}, 401, authenticated=False)
token = rotated['accessToken']
request('POST', '/auth/logout', {'refreshToken': rotated['refreshToken']}, 204)
request('POST', '/auth/refresh-token', {'refreshToken': rotated['refreshToken']}, 401, authenticated=False)
print(f'Passed {checks} API checks: auth, validation, stock, accounting, ledgers, reports, and refresh rotation.')
