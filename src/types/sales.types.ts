export type DocumentStatus = "Paid" | "Partially Paid" | "Unpaid" | "Overdue";

export interface DocumentItemDto {
  id: string;
  productId: string;
  productName: string;
  quantity: number;
  weightKg: number;
  unitPrice: number;
  lineTotal: number;
}

export interface SalesInvoiceDto {
  id: string;
  invoiceNumber: string;
  customerId: string | null;
  customerName: string;
  issueDate: string;
  dueDate: string;
  description: string;
  itemCount: number;
  status: DocumentStatus;
  discount: number;
  total: number;
  grandTotal: number;
  amountPaid: number;
  receivable: number;
  paymentMethod: string;
  weightNote: string;
  deletedAt: string | null;
  items: DocumentItemDto[];
}

export interface DocumentItemRequest {
  productId?: string;
  quantity: number;
  weightKg?: number;
  unitPrice: number;
}

export interface SalesCreateRequest {
  partyId?: string;
  description?: string;
  issueDate?: string;
  dueDate?: string;
  discount?: number;
  paidAmount?: number;
  totalAmount?: number;
  paymentMethod?: string;
  weightNote?: string;
  items?: DocumentItemRequest[];
}

export interface DocumentPaymentRequest {
  paymentDate: string;
  method: string;
  amount: number;
}
