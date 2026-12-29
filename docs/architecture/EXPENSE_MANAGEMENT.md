# Branch expenses

Configure an expense category and an active payment account in the branch currency. A draft and its submission carry no cash effect. Approval and rejection require expenses.approve and an actor distinct from the draft author and submitter. Record a reason when rejecting. Posting requires expenses.post. The authorized direct route uses the configured ceiling. A schedule generates a draft for a monthly occurrence on request. The occurrence is unique per schedule and date. There is no automatic disbursement or payroll.

Posted expenses debit Expense/category and credit GL/account. A reversal exchanges the original debit and credit and references the original event. Inspect the event timeline for the author, approval and posting actors. Approval is permission based. Separate sequential manager, owner and accountant signatures are not implemented.
