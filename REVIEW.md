# Review
Issues
- Packages 
    - 8 warnings due to security vulnerability
- DB
    - 1 warning due to FromSqlRaw
    - Inconsistent usage of repository pattern in the code
- Middleware
    - Wrong order for authorization & authentication
- SOLID
    - Violation of interface segregation principle in IRepository & OrderRepository
- Security
    - Jwt Key is maintained directly in the appsettings.json - should be maintained only in dev-json so that it never gets added in the repo