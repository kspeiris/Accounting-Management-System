// scripts/seed-mock-data.mjs
// Seeds realistic demo accounting data into a running Ledgerdesk instance.

export async function seed(customUrl) {
  const root = customUrl || process.env.LEDGERDESK_URL || `http://127.0.0.1:${process.env.LEDGERDESK_PORT || 5187}`;
  console.log(`Connecting to Ledgerdesk at ${root}...`);
  const req = async (path, options = {}) => {
    const res = await fetch(root + path, {
      headers: { 'Content-Type': 'application/json', ...options.headers },
      ...options,
    });
    if (!res.ok) {
      const text = await res.text().catch(() => '');
      throw new Error(`HTTP ${res.status} on ${options.method || 'GET'} ${path}: ${text}`);
    }
    const text = await res.text();
    return text ? JSON.parse(text) : null;
  };

  const health = await req('/api/v1/health');
  console.log(`Connected! System status: ${health.status}`);

  // Check if "Oceanic Exports & Trading Ltd" already exists
  const existingCompanies = await req('/api/v1/companies');
  const existing = existingCompanies.find(c => c.name === 'Oceanic Exports & Trading Ltd');
  if (existing) {
    console.log(`Company 'Oceanic Exports & Trading Ltd' (ID: ${existing.id}) already exists. Skipping creation.`);
    return existing;
  }

  console.log('Creating demo company: Oceanic Exports & Trading Ltd...');
  const company = await req('/api/v1/companies', {
    method: 'POST',
    body: JSON.stringify({
      name: 'Oceanic Exports & Trading Ltd',
      currency: 'LKR',
      yearStart: '2026-01-01',
      yearEnd: '2026-12-31',
      inventoryMethod: 'Fifo',
      retainedEarningsAccountId: null
    })
  });
  const cid = company.id;
  const api = `/api/v1/companies/${cid}`;
  console.log(`Company created with ID: ${cid}`);

  // Fetch branches
  const branches = await req(`${api}/branches`);
  const branchId = branches[0].id;

  // Fetch created default accounts
  const accounts = await req(`${api}/accounts`);
  const accountByCode = (c) => {
    const acc = accounts.find(a => a.code === c);
    if (!acc) throw new Error(`Account with code ${c} not found!`);
    return acc.id;
  };

  const cashBankId = accountByCode('1010');
  const pettyCashId = accountByCode('1000');
  const receivableId = accountByCode('1100');
  const inventoryId = accountByCode('1200');
  const inputTaxId = accountByCode('1300');
  const fixedAssetId = accountByCode('1500');
  const accumDepId = accountByCode('1510');
  const payableId = accountByCode('2000');
  const outputTaxId = accountByCode('2100');
  const shareCapitalId = accountByCode('3000');
  const salesRevenueId = accountByCode('4000');
  const serviceRevenueId = accountByCode('4100');
  const otherIncomeId = accountByCode('4200');
  const cogsId = accountByCode('5000');
  const officeExpId = accountByCode('6000');
  const rentExpId = accountByCode('6100');
  const utilitiesExpId = accountByCode('6200');
  const depExpId = accountByCode('6400');

  // 1. Create Tax Codes
  console.log('Configuring tax codes...');
  const vat18 = await req(`${api}/tax-codes`, {
    method: 'POST',
    body: JSON.stringify({
      code: 'VAT18',
      name: 'Value Added Tax 18%',
      kind: 'Vat',
      rate: 18.0,
      effectiveFrom: '2026-01-01',
      effectiveTo: null,
      inputAccountId: inputTaxId,
      outputAccountId: outputTaxId
    })
  });

  const sscl = await req(`${api}/tax-codes`, {
    method: 'POST',
    body: JSON.stringify({
      code: 'SSCL2.5',
      name: 'Social Security Contribution Levy 2.5%',
      kind: 'Other',
      rate: 2.5,
      effectiveFrom: '2026-01-01',
      effectiveTo: null,
      inputAccountId: inputTaxId,
      outputAccountId: outputTaxId
    })
  });

  // 2. Create Contacts (Customers and Vendors)
  console.log('Adding customers & vendors...');
  const customers = [
    { name: 'Apex Retailers Colombo', email: 'billing@apexretail.lk', phone: '+94 11 234 5678', address: '124 Galle Road, Colombo 03', taxNum: '102938475-7000' },
    { name: 'Kandy Super Centre', email: 'accounts@kandysc.lk', phone: '+94 81 223 3445', address: '45 Dalada Veediya, Kandy', taxNum: '293847561-7000' },
    { name: 'Galle Coastal Mart', email: 'procure@gallemart.com', phone: '+94 91 334 5566', address: '78 Main Street, Galle', taxNum: '483726194-7000' },
    { name: 'Lanka Agro Distribution', email: 'finance@lankaagro.lk', phone: '+94 11 556 7788', address: '15 High Level Rd, Nugegoda', taxNum: '918273645-7000' },
  ];

  const vendors = [
    { name: 'Ceylon Wholesale Packaging', email: 'orders@ceylonpackaging.lk', phone: '+94 11 445 6677', address: '99 Industrial Zone, Ja-Ela', taxNum: '556677889-7000' },
    { name: 'Southern Spice Plantations', email: 'info@southernspice.lk', phone: '+94 41 222 3344', address: 'Estate Office, Deniyaya', taxNum: '667788990-7000' },
    { name: 'Lanka Logistics & Freight', email: 'billing@lankalogistics.lk', phone: '+94 11 778 9900', address: 'Port Access Rd, Colombo 13', taxNum: '778899001-7000' },
    { name: 'Metropolitan Telecom & Power', email: 'support@metrotelec.lk', phone: '+94 11 200 1100', address: 'Union Place, Colombo 02', taxNum: '889900112-7000' }
  ];

  const customerEntities = [];
  for (const c of customers) {
    const res = await req(`${api}/contacts`, {
      method: 'POST',
      body: JSON.stringify({
        type: 'Customer',
        name: c.name,
        email: c.email,
        phone: c.phone,
        address: c.address,
        taxNumber: c.taxNum,
        paymentTerms: 30,
        creditLimit: 500000.0,
        active: true
      })
    });
    customerEntities.push(res);
  }

  const vendorEntities = [];
  for (const v of vendors) {
    const res = await req(`${api}/contacts`, {
      method: 'POST',
      body: JSON.stringify({
        type: 'Supplier',
        name: v.name,
        email: v.email,
        phone: v.phone,
        address: v.address,
        taxNumber: v.taxNum,
        paymentTerms: 15,
        creditLimit: 1000000.0,
        active: true
      })
    });
    vendorEntities.push(res);
  }

  // 3. Create Products (Tracked Inventory & Non-Tracked Services)
  console.log('Adding inventory and service catalog...');
  const products = [
    { sku: 'CIN-ALBA-1KG', name: 'Ceylon Alba Cinnamon 1kg Pack', category: 'Spices', barcode: '479100100001', unit: 'kg', tracked: true, sellPrice: 8500.0, buyPrice: 5800.0 },
    { sku: 'TEA-BOPF-500G', name: 'Pure Ceylon Black Tea BOPF 500g', category: 'Tea', barcode: '479100100002', unit: 'pack', tracked: true, sellPrice: 1650.0, buyPrice: 1100.0 },
    { sku: 'CARD-GR1-250G', name: 'Green Cardamom Grade 1 250g', category: 'Spices', barcode: '479100100003', unit: 'pack', tracked: true, sellPrice: 4200.0, buyPrice: 2900.0 },
    { sku: 'CLOV-HND-500G', name: 'Handpicked Whole Cloves 500g', category: 'Spices', barcode: '479100100004', unit: 'pack', tracked: true, sellPrice: 2800.0, buyPrice: 1950.0 },
    { sku: 'SRV-CONSULT', name: 'Export Quality Audit & Consultation', category: 'Services', barcode: null, unit: 'hour', tracked: false, sellPrice: 45000.0, buyPrice: 0.0 }
  ];

  const productEntities = [];
  for (const p of products) {
    const res = await req(`${api}/products`, {
      method: 'POST',
      body: JSON.stringify({
        sku: p.sku,
        name: p.name,
        category: p.category,
        barcode: p.barcode,
        unit: p.unit,
        tracked: p.tracked,
        sellPrice: p.sellPrice,
        buyPrice: p.buyPrice
      })
    });
    productEntities.push(res);
  }

  // 4. Initial Opening Journal / Capital Investment
  console.log('Posting initial capital contribution journal...');
  const capitalJournal = await req(`${api}/journals`, {
    method: 'POST',
    body: JSON.stringify({
      date: '2026-01-05',
      memo: 'Initial founder equity contribution and seed capital',
      reference: 'CAP-2026-01',
      branchId: branchId,
      lines: [
        { accountId: cashBankId, debit: 2500000.0, credit: 0.0, memo: 'Bank deposit for share capital' },
        { accountId: shareCapitalId, debit: 0.0, credit: 2500000.0, memo: 'Ordinary shares issued' }
      ],
      cashFlow: 'Financing'
    })
  });
  await req(`${api}/journals/${capitalJournal.id}/post`, { method: 'POST' });

  // 5. Stock Inflow / Opening Inventory
  console.log('Receiving initial stock lots...');
  const stockReceipts = [
    { prod: productEntities[0], qty: 100, cost: 5800.0, memo: 'Initial harvest batch - Alba Cinnamon' },
    { prod: productEntities[1], qty: 300, cost: 1100.0, memo: 'Factory dispatch lot #44 - Black Tea' },
    { prod: productEntities[2], qty: 80, cost: 2900.0, memo: 'Selected Grade 1 Cardamom shipment' },
    { prod: productEntities[3], qty: 150, cost: 1950.0, memo: 'Sun-dried Cloves stock intake' },
  ];

  for (const s of stockReceipts) {
    await req(`${api}/stock`, {
      method: 'POST',
      body: JSON.stringify({
        date: '2026-01-10',
        productId: s.prod.id,
        branchId: branchId,
        kind: 'Receipt',
        quantity: s.qty,
        unitCost: s.cost,
        offsetAccountId: cogsId,
        memo: s.memo
      })
    });
  }

  // 6. Vendor Bills & Payments
  console.log('Recording vendor bills & settling expenses...');
  const bills = [
    {
      vendor: vendorEntities[0],
      date: '2026-01-15',
      dueDate: '2026-01-30',
      reference: 'VND-INV-1092',
      lines: [
        { description: 'Custom printed spice packaging pouches & cartons', accountId: officeExpId, productId: null, taxCodeId: vat18.id, quantity: 500, unitPrice: 120.0, discount: 0, taxInclusive: false }
      ]
    },
    {
      vendor: vendorEntities[2],
      date: '2026-01-20',
      dueDate: '2026-02-05',
      reference: 'LLF-BL-4890',
      lines: [
        { description: 'Port freight and container handling', accountId: cogsId, productId: null, taxCodeId: null, quantity: 1, unitPrice: 75000.0, discount: 0, taxInclusive: false }
      ]
    },
    {
      vendor: vendorEntities[3],
      date: '2026-02-01',
      dueDate: '2026-02-15',
      reference: 'METRO-UTIL-029',
      lines: [
        { description: 'High-speed fiber connectivity & warehouse power', accountId: utilitiesExpId, productId: null, taxCodeId: sscl.id, quantity: 1, unitPrice: 38500.0, discount: 0, taxInclusive: false }
      ]
    }
  ];

  const postedBills = [];
  for (const b of bills) {
    const doc = await req(`${api}/documents`, {
      method: 'POST',
      body: JSON.stringify({
        type: 'Bill',
        date: b.date,
        dueDate: b.dueDate,
        branchId: branchId,
        contactId: b.vendor.id,
        cashAccountId: null,
        reference: b.reference,
        notes: 'Terms net 15 days',
        lines: b.lines,
        cashFlow: 'Operating'
      })
    });
    await req(`${api}/documents/${doc.id}/post`, { method: 'POST' });
    postedBills.push(doc);
  }

  // Make a vendor payment for the first bill
  console.log('Allocating bill payment to vendor...');
  await req(`${api}/payments`, {
    method: 'POST',
    body: JSON.stringify({
      date: '2026-01-28',
      contactId: vendorEntities[0].id,
      cashAccountId: cashBankId,
      method: 'BankTransfer',
      reference: 'TXN-VND-00192',
      key: `TXN-VND-${Date.now()}-1`,
      allocations: [
        { documentId: postedBills[0].id, amount: 70800.0 }
      ],
      cashFlow: 'Operating'
    })
  });

  // 7. Customer Invoices
  console.log('Generating customer sales invoices...');
  const invoices = [
    {
      customer: customerEntities[0],
      date: '2026-01-25',
      dueDate: '2026-02-24',
      reference: 'SO-2026-001',
      lines: [
        { description: 'Alba Cinnamon 1kg wholesale pack', accountId: salesRevenueId, productId: productEntities[0].id, taxCodeId: vat18.id, quantity: 25, unitPrice: 8500.0, discount: 0, taxInclusive: false },
        { description: 'Pure Ceylon Black Tea 500g', accountId: salesRevenueId, productId: productEntities[1].id, taxCodeId: vat18.id, quantity: 60, unitPrice: 1650.0, discount: 0, taxInclusive: false }
      ]
    },
    {
      customer: customerEntities[1],
      date: '2026-02-05',
      dueDate: '2026-03-07',
      reference: 'SO-2026-002',
      lines: [
        { description: 'Green Cardamom Grade 1 250g', accountId: salesRevenueId, productId: productEntities[2].id, taxCodeId: vat18.id, quantity: 20, unitPrice: 4200.0, discount: 0, taxInclusive: false },
        { description: 'Whole Cloves 500g', accountId: salesRevenueId, productId: productEntities[3].id, taxCodeId: vat18.id, quantity: 40, unitPrice: 2800.0, discount: 0, taxInclusive: false }
      ]
    },
    {
      customer: customerEntities[3],
      date: '2026-02-18',
      dueDate: '2026-03-20',
      reference: 'SO-2026-003',
      lines: [
        { description: 'Organic Certification advisory & quality report', accountId: serviceRevenueId, productId: productEntities[4].id, taxCodeId: null, quantity: 1, unitPrice: 45000.0, discount: 0, taxInclusive: false }
      ]
    }
  ];

  const postedInvoices = [];
  for (const inv of invoices) {
    const doc = await req(`${api}/documents`, {
      method: 'POST',
      body: JSON.stringify({
        type: 'Invoice',
        date: inv.date,
        dueDate: inv.dueDate,
        branchId: branchId,
        contactId: inv.customer.id,
        cashAccountId: null,
        reference: inv.reference,
        notes: 'Thank you for your business. Remit payment to Commercial Bank A/C 1010.',
        lines: inv.lines,
        cashFlow: 'Operating'
      })
    });
    await req(`${api}/documents/${doc.id}/post`, { method: 'POST' });
    postedInvoices.push(doc);
  }

  // Customer receipt for the first invoice (partial payment)
  console.log('Receiving customer receipt payment...');
  await req(`${api}/payments`, {
    method: 'POST',
    body: JSON.stringify({
      date: '2026-02-10',
      contactId: customerEntities[0].id,
      cashAccountId: cashBankId,
      method: 'BankTransfer',
      reference: 'SLIPS-CUST-9831',
      key: `RCPT-${Date.now()}-1`,
      allocations: [
        { documentId: postedInvoices[0].id, amount: 200000.0 }
      ],
      cashFlow: 'Operating'
    })
  });

  // 8. Fixed Assets
  console.log('Registering warehouse equipment & fixed assets...');
  await req(`${api}/assets`, {
    method: 'POST',
    body: JSON.stringify({
      name: 'Automated Spice Vacuum Packaging System',
      category: 'Plant & Machinery',
      acquired: '2026-01-08',
      cost: 450000.0,
      residual: 50000.0,
      usefulMonths: 60,
      method: 'StraightLine',
      annualRate: 20.0,
      branchId: branchId,
      offsetAccountId: cashBankId
    })
  });

  // 9. Monthly Budgets
  console.log('Setting financial performance targets & budgets...');
  const months = ['2026-01-01', '2026-02-01', '2026-03-01', '2026-04-01', '2026-05-01', '2026-06-01'];
  for (const m of months) {
    await req(`${api}/budgets`, {
      method: 'PUT',
      body: JSON.stringify({
        accountId: salesRevenueId,
        month: m,
        amount: 800000.0
      })
    });
    await req(`${api}/budgets`, {
      method: 'PUT',
      body: JSON.stringify({
        accountId: utilitiesExpId,
        month: m,
        amount: 45000.0
      })
    });
  }

  // 10. Recurring Expenses
  console.log('Scheduling recurring expenses...');
  await req(`${api}/recurring-expenses`, {
    method: 'POST',
    body: JSON.stringify({
      nextDate: '2026-03-01',
      intervalMonths: 1,
      name: 'Monthly Warehouse Lease',
      branchId: branchId,
      cashAccountId: cashBankId,
      expenseAccountId: rentExpId,
      supplierId: vendorEntities[0].id,
      amount: 85000.0,
      taxCodeId: null
    })
  });

  // 11. Bank Statement Import (CSV upload)
  console.log('Importing bank statement transactions...');
  const csvContent = [
    'date,reference,description,amount',
    '2026-01-05,CHQ-001,Capital Seed Deposit,2500000.00',
    '2026-01-28,FT-991,Supplier settlement - Packaging,-70800.00',
    '2026-02-10,TRF-110,Apex Retailers settlement,200000.00'
  ].join('\r\n');

  const formData = new FormData();
  formData.append('file', new Blob([csvContent], { type: 'text/csv' }), 'statement.csv');

  const importRes = await fetch(`${root}${api}/bank-lines/import?account=${cashBankId}`, {
    method: 'POST',
    body: formData
  });
  if (!importRes.ok) {
    const text = await importRes.text().catch(() => '');
    throw new Error(`HTTP ${importRes.status} on bank-lines import: ${text}`);
  }

  console.log('\n======================================================');
  console.log('Mock dataset successfully created!');
  console.log(`Company: "Oceanic Exports & Trading Ltd" (ID: ${cid})`);
  console.log('Includes:');
  console.log('- Default chart of accounts mapped and operational');
  console.log('- 4 Customers, 4 Vendors with tax numbers & credit limits');
  console.log('- 4 Tracked inventory spice/tea items + 1 Consulting service');
  console.log('- Opening inventory stock lots (FIFO)');
  console.log('- Initial founder equity journal (LKR 2,500,000)');
  console.log('- Posted vendor bills, payments, and expense records');
  console.log('- Posted customer invoices with partial receipts');
  console.log('- Tax codes (VAT 18%, SSCL 2.5%) with input/output tax accounts');
  console.log('- Plant & Machinery fixed asset with straight-line depreciation');
  console.log('- Monthly revenue and utility budget targets');
  console.log('- Monthly warehouse lease recurring expense schedule');
  console.log('- Bank statement lines imported for cash account 1010');
  console.log('======================================================\n');
  return company;
}

if (process.argv[1] && process.argv[1].endsWith('seed-mock-data.mjs')) {
  seed().catch(err => {
    console.error('Failed to seed mock data:', err);
    process.exit(1);
  });
}
