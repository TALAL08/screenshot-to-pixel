"""Payment / allocation / ledger scenarios. Run against a disposable, migrated API database only.

Env: LEDGERLY_API_URL (e.g. http://localhost:5000/api), LEDGERLY_TEST_EMAIL, LEDGERLY_TEST_PASSWORD.
Creates its own customers, vendor and product, so it can run repeatedly on the same test database.
"""
import json, os, uuid, threading, urllib.request, urllib.error
from datetime import date, timedelta

BASE = os.environ.get('LEDGERLY_API_URL', 'http://localhost:5000/api').rstrip('/')
TOKEN = None
checks = 0


def call(method, path, body=None):
    headers = {'Content-Type': 'application/json'}
    if TOKEN:
        headers['Authorization'] = 'Bearer ' + TOKEN
    req = urllib.request.Request(BASE + path, data=json.dumps(body).encode() if body is not None else None, headers=headers, method=method)
    try:
        resp = urllib.request.urlopen(req)
    except urllib.error.HTTPError as e:
        resp = e
    raw = resp.read().decode()
    return resp.code, (json.loads(raw) if raw else None)


def req(method, path, body=None, status=200):
    global checks
    code, data = call(method, path, body)
    assert code == status, (method, path, code, data)
    checks += 1
    return data


def day(n):
    return (date.today() - timedelta(days=n)).isoformat()


def eq(actual, expected, label):
    global checks
    assert abs(float(actual) - float(expected)) < 0.005, f'{label}: expected {expected}, got {actual}'
    checks += 1


TOKEN = req('POST', '/auth/login', {'email': os.environ['LEDGERLY_TEST_EMAIL'], 'password': os.environ['LEDGERLY_TEST_PASSWORD']})['accessToken']
sfx = uuid.uuid4().hex[:8]


def party(kind, name, opening=0):
    return req('POST', f'/{kind}', {'name': f'{name} {sfx}', 'company': None, 'phone': None, 'status': 'Active', 'balanceDue': opening}, 201)


cust = party('customers', 'Alloc customer')
other = party('customers', 'Other customer')
opening_cust = party('customers', 'Opening customer', 1000)
vendor = party('vendors', 'Alloc vendor')
prod = req('POST', '/products', {'name': 'Alloc item', 'sku': 'ALLOC-' + sfx, 'category': 'Tests', 'stockQuantity': 100000, 'reorderLevel': 1, 'unitPrice': 100}, 201)


def lines(qty, price=100):
    return [{'productId': prod['id'], 'quantity': qty, 'unitPrice': price}]


def sale(customer, issued, qty=None, received=0, discount=0, description=None, total=0, status=201):
    body = {'partyId': customer['id'] if customer else None, 'issueDate': issued, 'discount': discount, 'paidAmount': received,
            'paymentMethod': 'Cash', 'description': description, 'totalAmount': total, 'items': lines(qty) if qty else []}
    return req('POST', '/sales', body, status)


def edit(doc, customer, qty, received, discount=0, status=200, kind='sales'):
    body = {'partyId': customer['id'] if customer else None, 'issueDate': doc.get('issueDate') or doc.get('orderDate'), 'discount': discount,
            'paidAmount': received, 'paymentMethod': 'Cash', 'description': doc['description'], 'totalAmount': 0, 'items': lines(qty)}
    return req('PUT', f"/{kind}/{doc['id']}", body, status)


def payments_for(doc_id):
    items = req('GET', '/payments?pageSize=100')['items']
    return [p for p in items if p['sourceDocumentId'] == doc_id or any(a['documentId'] == doc_id for a in p['allocations'])]


def balance(p, kind='customers'):
    return req('GET', f"/{kind}/{p['id']}")['balanceDue']


def check_consistency(p, kind='customers'):
    """Ledger, statement, invoices and payments must all agree for one party."""
    docs_path = '/sales' if kind == 'customers' else '/purchases'
    docs = [d for d in req('GET', f'{docs_path}?pageSize=100')['items'] if d.get('customerId', d.get('vendorId')) == p['id']]
    pays = [x for x in req('GET', '/payments?pageSize=100')['items'] if x['partyId'] == p['id']]
    for d in docs:
        assert d['amountPaid'] <= d['grandTotal'] + 0.001, ('over-allocated', d)
        eq(d['amountPaid'], sum(x['appliedAmount'] for x in d['payments']), 'invoice paid = applied payments')
        eq(d['grandTotal'] - d['amountPaid'], d.get('receivable', d.get('payable')), 'outstanding')
    for x in pays:
        eq(x['allocatedAmount'] + x['unallocatedAmount'], x['amount'], 'payment fully accounted')
        assert x['unallocatedAmount'] >= -0.001
        for a in x['allocations']:
            if a['documentId']:
                assert any(d['id'] == a['documentId'] for d in docs), ('allocated to another party', a)
    ledger = req('GET', f"/{kind}/{p['id']}/ledger?pageSize=100")['items']
    eq(ledger[-1]['balance'], balance(p, kind), 'ledger closing = balance')
    applied_to_opening = sum(a['amount'] for x in pays for a in x['allocations'] if a['documentId'] is None)
    outstanding = sum(d['grandTotal'] - d['amountPaid'] for d in docs)
    credit = sum(x['unallocatedAmount'] for x in pays)
    opening = ledger[0]['debit']
    eq(balance(p, kind), opening - applied_to_opening + outstanding - credit, 'balance = open items - credit')


# 1. Zero received: no payment, unpaid invoice.
s0 = sale(cust, day(30), qty=10)
eq(s0['amountPaid'], 0, 'zero received'); assert s0['status'] in ('Unpaid', 'Overdue')
assert payments_for(s0['id']) == []

# 2. Partial received on create: payment appears in Payment Records, bound to its invoice.
s1 = sale(cust, day(29), qty=10, received=400)
eq(s1['amountPaid'], 400, 'partial'); eq(s1['amountReceivedOnOrder'], 400, 'order receipt'); assert s1['status'] == 'Partially Paid'
p1 = payments_for(s1['id'])
assert len(p1) == 1 and p1[0]['source'] == 'Order' and p1[0]['allocations'][0]['documentNumber'] == s1['invoiceNumber'], p1
eq(balance(cust), 1000 + 600, 'balance after partial')

# 3. Full received on create.
s2 = sale(cust, day(28), qty=5, received=500)
assert s2['status'] == 'Paid'

# 4/5/6/7. Editing amount received adjusts the same payment, never duplicates.
pid = p1[0]['id']
s1 = edit(s1, cust, 10, 700); eq(s1['amountPaid'], 700, 'raised')
s1 = edit(s1, cust, 10, 700); s1 = edit(s1, cust, 10, 700)
p1 = payments_for(s1['id']); assert len(p1) == 1 and p1[0]['id'] == pid, p1
s1 = edit(s1, cust, 10, 250); eq(s1['amountPaid'], 250, 'reduced'); eq(payments_for(s1['id'])[0]['amount'], 250, 'payment reduced')
s1 = edit(s1, cust, 10, 0); eq(s1['amountPaid'], 0, 'cleared'); assert payments_for(s1['id']) == []
s1 = edit(s1, cust, 10, 300); assert len(payments_for(s1['id'])) == 1
edit(s1, cust, 10, 1000.01, status=422)  # more than grand total
s1 = edit(s1, cust, 12, 300); eq(s1['grandTotal'], 1200, 'line edit works')
check_consistency(cust)

# 8. FIFO from Payment Records (the documented example).
f = party('customers', 'FIFO customer')
inv1, inv2, inv3 = sale(f, day(20), qty=50), sale(f, day(15), qty=30), sale(f, day(10), qty=40)
pay = req('POST', '/payments', {'partyId': f['id'], 'partyType': 'Customer', 'paymentDate': day(1), 'method': 'Cash', 'amount': 7000}, 201)
assert [(a['documentNumber'], a['amount']) for a in pay['allocations']] == [(inv1['invoiceNumber'], 5000), (inv2['invoiceNumber'], 2000)], pay
got = {d['id']: d for d in req('GET', '/sales?pageSize=100')['items']}
eq(got[inv1['id']]['receivable'], 0, 'INV-001'); eq(got[inv2['id']]['receivable'], 1000, 'INV-002'); eq(got[inv3['id']]['receivable'], 4000, 'INV-003')
assert got[inv1['id']]['status'] == 'Paid' and got[inv2['id']]['status'] == 'Partially Paid'
# Cannot pay more than the balance; nothing is dropped.
req('POST', '/payments', {'partyId': f['id'], 'partyType': 'Customer', 'paymentDate': day(0), 'method': 'Cash', 'amount': 5000.01}, 422)
check_consistency(f)

# 9. Raising "amount received" cannot displace money already applied by other payments.
edit(inv1, f, 50, 1, status=422)
# 10. A payment recorded on one invoice is listed and bound to it.
r = req('POST', f"/sales/{inv3['id']}/payments", {'paymentDate': day(0), 'method': 'Card', 'amount': 1000})
eq(r['amountPaid'], 1000, 'invoice payment'); assert any(p['source'] == 'Invoice' for p in payments_for(inv3['id']))
req('POST', f"/sales/{inv3['id']}/payments", {'paymentDate': day(0), 'method': 'Card', 'amount': 3000.01}, 422)

# 11. Reducing an invoice below what a FIFO payment applied releases the excess to the next invoice.
inv1 = edit(inv1, f, 30, 0)  # 5000 -> 3000: 2000 of the 7000 flows to INV-002 (1000) and INV-003 (1000)
got = {d['id']: d for d in req('GET', '/sales?pageSize=100')['items']}
eq(got[inv1['id']]['receivable'], 0, 'shrunk'); eq(got[inv2['id']]['receivable'], 0, 'reflow 2'); eq(got[inv3['id']]['receivable'], 2000, 'reflow 3')
check_consistency(f)

# 12. Deleting an invoice voids its own payments and re-applies Payment Records money elsewhere.
inv4 = sale(f, day(5), qty=10, received=200)
req('DELETE', f"/sales/{inv2['id']}", None, 204)  # 3000 FIFO money is released -> INV-003 (2000) + INV-004 (800)
got = {d['id']: d for d in req('GET', '/sales?pageSize=100')['items']}
eq(got[inv3['id']]['receivable'], 0, 'after delete 3'); eq(got[inv4['id']]['receivable'], 0, 'after delete 4')
pay = req('GET', f"/payments/{pay['id']}")
eq(pay['unallocatedAmount'], 200, 'excess kept as customer credit')
eq(balance(f), -200, 'credit shows as negative balance')
check_consistency(f)
req('DELETE', f"/sales/{inv4['id']}", None, 204)
eq(req('GET', f"/payments/{pay['id']}")['unallocatedAmount'], 1000, 'credit after second delete')
assert not any(p['source'] == 'Order' for p in payments_for(inv4['id'])), 'order payment of deleted invoice must be voided'
check_consistency(f)
# A new invoice automatically consumes existing customer credit.
inv5 = sale(f, day(0), qty=10)
eq(inv5['amountPaid'], 1000, 'credit applied to new invoice'); eq(balance(f), 0, 'credit used')
check_consistency(f)

# 13. Moving an invoice to another customer moves its own payment; other customers' money never follows.
m = sale(cust, day(3), qty=4, received=100)
moved = edit(m, other, 4, 100)
mp = payments_for(m['id'])
assert len(mp) == 1 and mp[0]['partyId'] == other['id'], mp
eq(moved['amountPaid'], 100, 'moved invoice keeps its payment')
check_consistency(cust); check_consistency(other)

# 14. Opening balance is the oldest debt: Payment Records money settles it before invoices.
oi = sale(opening_cust, day(2), qty=10)
op = req('POST', '/payments', {'partyId': opening_cust['id'], 'partyType': 'Customer', 'paymentDate': day(0), 'method': 'Cash', 'amount': 1500}, 201)
assert [(a['documentNumber'], a['amount']) for a in op['allocations']] == [('Opening balance', 1000), (oi['invoiceNumber'], 500)], op
check_consistency(opening_cust)

# 15. Discounts are respected in invoice status, balances and ledger.
dc = party('customers', 'Discount customer')
ds = sale(dc, day(1), qty=10, discount=100, received=900)
assert ds['status'] == 'Paid', ds
eq(balance(dc), 0, 'discounted invoice fully paid')
check_consistency(dc)

# 16. Walk-in sales (no customer): allowed unpaid; a payment recorded later is listed and applied.
wi = sale(None, day(0), description='Walk-in ' + sfx, total=500)
sale(None, day(0), description='Walk-in paid', total=500, received=100, status=422)
wi = req('POST', f"/sales/{wi['id']}/payments", {'paymentDate': day(0), 'method': 'Cash', 'amount': 200})
eq(wi['amountPaid'], 200, 'walk-in payment'); assert payments_for(wi['id'])[0]['partyName'] == 'Walk-in customer'

# 17. Vendors follow the same rules.
po1 = req('POST', '/purchases', {'partyId': vendor['id'], 'issueDate': day(9), 'discount': 0, 'paidAmount': 300, 'paymentMethod': 'Cash', 'totalAmount': 0, 'items': lines(10)}, 201)
po2 = req('POST', '/purchases', {'partyId': vendor['id'], 'issueDate': day(8), 'discount': 0, 'paidAmount': 0, 'paymentMethod': 'Cash', 'totalAmount': 0, 'items': lines(10)}, 201)
vp = req('POST', '/payments', {'partyId': vendor['id'], 'partyType': 'Vendor', 'paymentDate': day(0), 'method': 'Cash', 'amount': 1000}, 201)
assert [(a['documentNumber'], a['amount']) for a in vp['allocations']] == [(po1['purchaseNumber'], 700), (po2['purchaseNumber'], 300)], vp
check_consistency(vendor, 'vendors')

# 18. Concurrent payments cannot over-pay or double-allocate.
cc = party('customers', 'Concurrent customer')
sale(cc, day(1), qty=10)
codes = []
def pay_all():
    codes.append(call('POST', '/payments', {'partyId': cc['id'], 'partyType': 'Customer', 'paymentDate': day(0), 'method': 'Cash', 'amount': 1000})[0])
threads = [threading.Thread(target=pay_all) for _ in range(6)]
[t.start() for t in threads]; [t.join() for t in threads]
assert codes.count(201) == 1 and all(c in (201, 409, 422) for c in codes), codes
eq(balance(cc), 0, 'exactly one concurrent payment accepted')
check_consistency(cc)

# 19. Statement shows every payment once, with the invoices it settled.
st = req('GET', f"/customers/{f['id']}/statement?from={day(60)}&to={day(0)}")
eq(st['closingBalance'], balance(f), 'statement closing = balance')
assert any('Payment Received' in r['description'] and inv1['invoiceNumber'] in r['description'] for r in st['rows']), st['rows']

print(f'{checks} payment/allocation checks passed')
