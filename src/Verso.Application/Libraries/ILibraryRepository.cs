using Verso.Domain.Libraries;

namespace Verso.Application.Libraries;

public interface ILibraryRepository
{
    void Add(Library library);
}
