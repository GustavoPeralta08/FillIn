using Microsoft.AspNetCore.Identity;

namespace FillIn.Modules.Identity.Domain;

public class Role : IdentityRole<Guid>
{
    public Role()
    {
        Id = Guid.CreateVersion7();
    }
}
