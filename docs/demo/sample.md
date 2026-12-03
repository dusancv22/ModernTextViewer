# Online order plan (draft)

Invented sample document for trying ModernTextViewer. **Harbor Street Bakery** is not a real business.

```mermaid
flowchart LR
    A[Order placed] --> B{In stock?}
    B -->|Yes| C[Pack order]
    B -->|No| D[Offer another item]
    D --> C
    C --> E[Ready for pickup]
```

## Opening week

| Task | Owner | Status |
|------|-------|--------|
| Choose the draft menu | Kitchen | Done |
| Test the order form | Front desk | In progress |
| Print pickup labels | Front desk | Planned |

- [x] Agree on pickup hours
- [ ] Review the draft price list
- [ ] Place three test orders

> Try it: use Find and Replace (Ctrl+F) to mark this plan as final.
