// SPDX-License-Identifier: MIT
pragma solidity 0.8.30;

import {AccessControl} from "@openzeppelin/contracts/access/AccessControl.sol";
import {ERC721} from "@openzeppelin/contracts/token/ERC721/ERC721.sol";

/// @notice A developer's registry of products and transferable license NFTs.
contract EtherealSteleLicense is ERC721, AccessControl {
    // Keep these values in sync with the C# ProductKind enum.
    enum ProductKind { License, Asset }

    struct Product {
        ProductKind kind;
        bytes32 contentKeyHash;
        bool registered;
    }

    bytes32 public constant MINTER_ROLE = keccak256("MINTER_ROLE");

    error InvalidAdmin();
    error ProductAlreadyRegistered(uint256 productId);
    error UnknownProduct(uint256 productId);
    error InvalidContentKeyHash(ProductKind kind);

    event ProductRegistered(uint256 indexed productId, ProductKind kind, bytes32 contentKeyHash);
    event LicenseMinted(uint256 indexed tokenId, uint256 indexed productId, address indexed recipient);

    mapping(uint256 productId => Product) private _products;
    mapping(uint256 tokenId => uint256) private _productIds;
    uint256 private _nextTokenId = 1;
    string private _metadataBaseURI;

    /// @param metadataBaseURI Prefix for tokenURI, including any trailing separator.
    /// @param admin Initial product administrator and minter.
    constructor(string memory name, string memory symbol, string memory metadataBaseURI, address admin)
        ERC721(name, symbol)
    {
        if (admin == address(0)) revert InvalidAdmin();
        _metadataBaseURI = metadataBaseURI;
        _grantRole(DEFAULT_ADMIN_ROLE, admin);
        _grantRole(MINTER_ROLE, admin);
    }

    /// @notice Registers an immutable product. A zero hash represents no content key.
    function registerProduct(uint256 productId, ProductKind kind, bytes32 contentKeyHash)
        external
        onlyRole(DEFAULT_ADMIN_ROLE)
    {
        if (_products[productId].registered) revert ProductAlreadyRegistered(productId);
        if ((kind == ProductKind.Asset) != (contentKeyHash != bytes32(0))) {
            revert InvalidContentKeyHash(kind);
        }

        _products[productId] = Product(kind, contentKeyHash, true);
        emit ProductRegistered(productId, kind, contentKeyHash);
    }

    /// @notice Returns the kind and content key commitment of an existing product.
    function getProduct(uint256 productId) public view returns (ProductKind kind, bytes32 contentKeyHash) {
        Product storage product = _products[productId];
        if (!product.registered) revert UnknownProduct(productId);
        return (product.kind, product.contentKeyHash);
    }

    /// @notice Mints a license for a registered product. The receipt includes its token ID.
    function mint(uint256 productId, address recipient) external onlyRole(MINTER_ROLE) returns (uint256 tokenId) {
        if (!_products[productId].registered) revert UnknownProduct(productId);

        tokenId = _nextTokenId++;
        _productIds[tokenId] = productId;
        _safeMint(recipient, tokenId);
        emit LicenseMinted(tokenId, productId, recipient);
    }

    /// @notice Returns the token's product, current owner, and ERC-721 metadata URI.
    function getLicense(uint256 tokenId) external view returns (uint256 productId, address owner, string memory uri) {
        owner = ownerOf(tokenId);
        return (_productIds[tokenId], owner, tokenURI(tokenId));
    }

    function supportsInterface(bytes4 interfaceId) public view override(ERC721, AccessControl) returns (bool) {
        return super.supportsInterface(interfaceId);
    }

    function _baseURI() internal view override returns (string memory) {
        return _metadataBaseURI;
    }
}
